using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddTransient<PriceTag>();
services.AddScoped<Cart>();
services.AddSingleton<ProductCatalog>();

using (var app = services.BuildServiceProvider(validateScopes: true))
{
    ShowProduct(app, "A");
    ShowProduct(app, "B");
    Console.WriteLine("Application stopping");
}

static void ShowProduct(IServiceProvider app, string request)
{
    Console.WriteLine($"Request {request} · GET /products/42");
    // Simulate ASP.NET Core by creating a scope for each request.
    using var scope = app.CreateScope();
    var di = scope.ServiceProvider;

    for (var lookup = 1; lookup <= 2; lookup++)
    {
        var tag = di.GetRequiredService<PriceTag>();
        var cart = di.GetRequiredService<Cart>();
        var catalog = di.GetRequiredService<ProductCatalog>();
        Console.WriteLine($"  {request}{lookup} · {tag} · {cart} · {catalog}");
    }
    // The name 'cart' is out of scope. DI disposes the cart when this method ends.
}

sealed class PriceTag : Tracked<PriceTag> { }
sealed class Cart : Tracked<Cart> { }
sealed class ProductCatalog : Tracked<ProductCatalog> { }

// Track instances for this experiment. Each type has its own counter.
abstract class Tracked<T> : IDisposable
{
    private static int lastId;
    private readonly int id = Interlocked.Increment(ref lastId);

    public override string ToString() => $"{typeof(T).Name} {id}";
    public void Dispose() => Console.WriteLine($"  Dispose · {this}");
}
