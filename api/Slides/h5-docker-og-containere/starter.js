// The player is sandboxed. Keep every file selectable in the offline document.
(() => {
  'use strict';
  const files = {
    'docker-compose.yml': `services:
  db:
    image: postgres:17
    environment:
      POSTGRES_DB: coldchain
      POSTGRES_USER: lab
      POSTGRES_PASSWORD: \${POSTGRES_PASSWORD:?Missing lab password}
    volumes:
      - readings:/var/lib/postgresql/data
      - ./check.sql:/check.sql:ro
    healthcheck:
      test: ["CMD", "pg_isready", "-h", "127.0.0.1", "-U", "lab", "-d", "coldchain"]
      interval: 2s
      timeout: 2s
      retries: 20

  ingest:
    build: .
    environment:
      DB_HOST: localhost
      DB_PASSWORD: \${POSTGRES_PASSWORD:?Missing lab password}
    depends_on:
      db:
        condition: service_healthy

volumes:
  readings:`,
    'Dockerfile': `FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Ingest.csproj .
RUN dotnet restore
COPY Program.cs .
RUN dotnet publish -c Release --no-restore -o /out

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /out .
USER app
ENTRYPOINT ["dotnet", "Ingest.dll"]`,
    'Ingest.csproj': `<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Npgsql" Version="10.0.4" />
  </ItemGroup>
</Project>`,
    'Program.cs': `using System.Net.Sockets;
using Npgsql;

var settings = new NpgsqlConnectionStringBuilder
{
    Host = Environment.GetEnvironmentVariable("DB_HOST"),
    GssEncryptionMode = GssEncryptionMode.Disable,
    Username = "lab",
    Password = Environment.GetEnvironmentVariable("DB_PASSWORD"),
    Database = "coldchain"
};

await using var db = new NpgsqlConnection(settings.ConnectionString);
try
{
    await db.OpenAsync();
}
catch (NpgsqlException ex) when (ex.GetBaseException() is SocketException
                                { SocketErrorCode: SocketError.ConnectionRefused })
{
    Console.Error.WriteLine($"Connection refused: {settings.Host}:{settings.Port}");
    return 1;
}

// TR-07 / edge-07 / TC-07 / T-42
await using var command = new NpgsqlCommand("""
    CREATE TABLE IF NOT EXISTS readings (
        event_id text PRIMARY KEY,
        measured_at timestamptz NOT NULL,
        temp_c numeric(4,1) NOT NULL
    );
    INSERT INTO readings VALUES
        ('m-101', '2026-01-15 08:00:00+00', 4.1),
        ('m-102', '2026-01-15 08:01:00+00', 4.4),
        ('m-103', '2026-01-15 08:02:00+00', 8.2),
        ('m-104', '2026-01-15 08:03:00+00', 8.6),
        ('m-105', '2026-01-15 08:04:00+00', 4.7),
        ('m-106', '2026-01-15 08:05:00+00', 4.6)
    ON CONFLICT (event_id) DO NOTHING;
    """, db);

Console.WriteLine($"Inserted: {await command.ExecuteNonQueryAsync()}");
return 0;`,
    'check.sql': `SELECT count(*) AS total,
       max(temp_c) AS peak,
       string_agg(event_id, ',' ORDER BY measured_at) AS events
FROM readings;`,
    '.dockerignore': `*
!Ingest.csproj
!Program.cs`,
    '.gitignore': `.env
bin/
obj/`
  };
  const script = [
    "& {",
    "$ErrorActionPreference = 'Stop'",
    "if ($env:COMPOSE_PROJECT_NAME -or $env:COMPOSE_FILE -or $env:COMPOSE_ENV_FILES -or $env:POSTGRES_PASSWORD) { throw 'Open a clean terminal first.' }",
    "$project = 'coldchain-' + [guid]::NewGuid().ToString('N').Substring(0, 24)",
    "$folder = New-Item -ItemType Directory -Path (Join-Path $PWD $project)",
    "Set-Location -LiteralPath $folder.FullName",
    "function Write-LabFile($name, $content) {",
    "    [IO.File]::WriteAllText((Join-Path $PWD $name), $content + [Environment]::NewLine)",
    "}",
    "$password = [guid]::NewGuid().ToString('N')",
    'Write-LabFile ".env" "COMPOSE_PROJECT_NAME=$project`nPOSTGRES_PASSWORD=$password"',
    ...Object.entries(files).map(([name, body]) => "Write-LabFile '" + name + "' @'\n" + body + "\n'@"),
    "Write-Host \"Project ready: $project\"",
    "}"
  ].join('\n');
  const menu = document.getElementById('files');
  const field = document.getElementById('setup');
  for (const name of ['Startscript · PowerShell', ...Object.keys(files)]) menu.add(new Option(name));
  const showFile = () => {
    field.value = files[menu.value] ?? script;
    field.scrollTop = field.scrollLeft = 0;
  };
  showFile();
  menu.addEventListener('change', showFile);
  document.querySelector('[data-select="setup"]').addEventListener('click', () => {
    menu.selectedIndex = 0;
    showFile();
    field.focus();
    field.select();
  });
})();
