using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddTransient<Prisskilt>();
services.AddScoped<Kurv>();
services.AddSingleton<Varekatalog>();

using (var app = services.BuildServiceProvider(validateScopes: true))
{
    VisVare(app, "A");
    VisVare(app, "B");
    Console.WriteLine("Appen stopper");
}

static void VisVare(IServiceProvider app, string kald)
{
    Console.WriteLine($"Kald {kald} · GET /varer/42");
    // Her spiller vi selv rollen som ASP.NET Core og opretter et scope pr. kald.
    using var scope = app.CreateScope();
    var di = scope.ServiceProvider;

    for (var opslag = 1; opslag <= 2; opslag++)
    {
        var skilt = di.GetRequiredService<Prisskilt>();
        var kurv = di.GetRequiredService<Kurv>();
        var katalog = di.GetRequiredService<Varekatalog>();
        Console.WriteLine($"  {kald}{opslag} · {skilt} · {kurv} · {katalog}");
    }
    // Navnet 'kurv' er ude af scope. Først når metoden slutter, rydder DI op.
}

sealed class Prisskilt : Sporet<Prisskilt> { }
sealed class Kurv : Sporet<Kurv> { }
sealed class Varekatalog : Sporet<Varekatalog> { }

// Måleudstyr til forsøget. Hver type har sin egen tæller.
abstract class Sporet<T> : IDisposable
{
    private static int sidsteNummer;
    private readonly int nummer = Interlocked.Increment(ref sidsteNummer);

    public override string ToString() => $"{typeof(T).Name} {nummer}";
    public void Dispose() => Console.WriteLine($"  Dispose · {this}");
}
