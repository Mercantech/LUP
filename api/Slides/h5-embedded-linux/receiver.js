Object.assign(window.ColdKit, {
    'Receiver/Receiver.csproj': String.raw`<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="RabbitMQ.Client" Version="7.2.0" />
    <PackageReference Include="Npgsql" Version="10.0.4" />
  </ItemGroup>
</Project>
`,
    'Receiver/Program.cs': String.raw`using System.Text.Json;
using System.Text.RegularExpressions;
using Npgsql;
using RabbitMQ.Client;

try
{
    var broker = new Uri(Required("AMQP_URL"));
    if (broker.Scheme != "amqps" || broker.Query != "" || broker.UserInfo == "")
        throw new InvalidOperationException("Expected an AMQPS URL with credentials and no query.");
    var factory = new ConnectionFactory { Uri = broker, AutomaticRecoveryEnabled = false };
    var config = new NpgsqlConnectionStringBuilder(Required("PG_CONNECTION")) { SslMode = SslMode.VerifyFull };
    await using var db = new NpgsqlConnection(config.ConnectionString);
    await db.OpenAsync();
    await using var connection = await factory.CreateConnectionAsync();
    await using var channel = await connection.CreateChannelAsync();
    var json = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        RespectRequiredConstructorParameters = true
    };

    Console.WriteLine("Waiting for coldchain");
    // Pull one message at a time for this low-rate lab.
    while (true)
    {
        var delivery = await channel.BasicGetAsync("coldchain", autoAck: false);
        if (delivery is null)
        {
            await Task.Delay(1000);
            continue;
        }

        var sample = JsonSerializer.Deserialize<Sample>(delivery.Body.Span, json);
        if (sample is not { TruckId: "TR-07", GatewayId: "edge-07", TripId: "T-42", SensorId: "TC-07" }
            || !Regex.IsMatch(sample.EventId ?? "", @"\Am-[0-9]{3}\z")
            || sample.TempC is < -40 or > 85 || sample.MeasuredAt.Kind != DateTimeKind.Utc)
            throw new InvalidDataException("Invalid coldchain sample.");

        bool inserted = await StoreAsync(db, sample);
        await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
        Console.WriteLine($"{sample.EventId} {(inserted ? "inserted" : "duplicate")} ack");
    }
}
catch (Exception error)
{
    // Do not log credentials or payloads. Closing the channel requeues unacked deliveries.
    Console.Error.WriteLine($"Receiver stopped: {error.GetType().Name}");
    return 1;
}

static string Required(string name) =>
    Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name);

static async Task<bool> StoreAsync(NpgsqlConnection db, Sample sample)
{
    await using var tx = await db.BeginTransactionAsync();
    await using var claim = new NpgsqlCommand("""
        INSERT INTO inbox(event_id) VALUES ($1)
        ON CONFLICT DO NOTHING RETURNING event_id
        """, db, tx);
    claim.Parameters.AddWithValue(sample.EventId);
    bool inserted = await claim.ExecuteScalarAsync() is not null;
    if (inserted)
    {
        await using var save = new NpgsqlCommand("""
            INSERT INTO measurements
                (measured_at, temp_c, trip_id, sensor_id, truck_id, gateway_id, event_id)
            VALUES ($1, $2, $3, $4, $5, $6, $7)
            """, db, tx);
        save.Parameters.AddWithValue(sample.MeasuredAt);
        save.Parameters.AddWithValue(sample.TempC);
        save.Parameters.AddWithValue(sample.TripId);
        save.Parameters.AddWithValue(sample.SensorId);
        save.Parameters.AddWithValue(sample.TruckId);
        save.Parameters.AddWithValue(sample.GatewayId);
        save.Parameters.AddWithValue(sample.EventId);
        await save.ExecuteNonQueryAsync();
    }
    await tx.CommitAsync();
    return inserted;
}

record Sample(string EventId, DateTime MeasuredAt, decimal TempC, string TripId,
              string SensorId, string TruckId, string GatewayId);
`,
    'Receiver/schema.sql': String.raw`-- Run once in a new lab database with TimescaleDB 2.20 or newer.
BEGIN;
CREATE EXTENSION IF NOT EXISTS timescaledb;

CREATE TABLE inbox (event_id text PRIMARY KEY);
CREATE TABLE measurements (
    measured_at timestamptz NOT NULL,
    temp_c numeric NOT NULL CHECK (temp_c BETWEEN -40 AND 85),
    trip_id text NOT NULL,
    sensor_id text NOT NULL,
    truck_id text NOT NULL,
    gateway_id text NOT NULL,
    event_id text NOT NULL
) WITH (tsdb.hypertable, tsdb.partition_column = 'measured_at');
COMMIT;
`,
    'Receiver/README.md': String.raw`# Central modtager til T-42

Brug én isoleret undervisningsdatabase og én RabbitMQ-vhost pr. holdforsøg.
De seks id'er er kun unikke i dette forsøg. I drift skal hvert id være
globalt unikt og genbruges med uændret indhold ved genlevering.

1. Få en administrator til at køre schema.sql én gang i en tom PostgreSQL-database med TimescaleDB 2.20 eller nyere. Brug en separat tjenestekonto med adgang til databasen og skemaet samt INSERT på begge tabeller og SELECT på inbox.event_id. Brug en læsekonto til kontrol og Grafana.
2. Opret den holdbare kø coldchain i samme RabbitMQ-vhost som gatewayen. Giv modtageren læseret på køen. Hold afsenderens legitimationsoplysninger adskilt.
3. Indlæs AMQP_URL som amqps:// med bruger, adgangskode, vært og vhost uden queryparametre. Indlæs PG_CONNECTION som Npgsql-forbindelsesstreng med Host, Database, Username og Password. Brug et lokalt hemmelighedslager. Begge servercertifikater skal være gyldige for værtsnavnene og betroet på maskinen. Programmet kræver VerifyFull mod PostgreSQL.
4. Kør dotnet run i mappen Receiver med .NET 10 SDK. Start afsenderen. Forvent seks linjer med inserted ack. Genafsend m-103 med samme indhold og forvent duplicate ack.
5. Kontrollér med denne SQL i UTC. Sammenhold alle seks rækker med turens tider og temperaturer. Hver kopioptælling skal være 1.

~~~sql
SET TIME ZONE 'UTC';
SELECT event_id, measured_at, temp_c,
       count(*) OVER (PARTITION BY event_id) AS copies
FROM measurements WHERE trip_id = 'T-42'
ORDER BY measured_at;
~~~

Modtageren henter én besked ad gangen for at gøre rækkefølgen tydelig ved én måling i minuttet. Ved større trafik bruges en vedvarende consumer. PostgreSQL gemmer id og måling i samme transaktion. Et udfald efter commit og før ACK kan give en genlevering. Den eksisterende nøgle i inbox stopper endnu en indsættelse.

Ved fejl lukker processen uden at kvittere for den aktuelle besked. RabbitMQ kan så levere den igen. Ret forbindelsen eller databasen og genstart. En ugyldig besked kan blokere forsøget. Lad underviseren undersøge og isolere den før genstart. Stop normalt med Ctrl+C.

- https://www.rabbitmq.com/docs/confirms#automatic-requeueing
- https://www.postgresql.org/docs/current/sql-insert.html#SQL-ON-CONFLICT
- https://www.tigerdata.com/docs/reference/timescaledb/hypertables/create_table
`
});
