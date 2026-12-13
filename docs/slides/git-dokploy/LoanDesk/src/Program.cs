using LoanDesk;

// Self-probe without installing a shell or curl in the runtime image.
if (args is ["--healthcheck"])
{
    try
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        using var response = await client.GetAsync("http://127.0.0.1:8080/health");
        return response.IsSuccessStatusCode ? 0 : 1;
    }
    catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

var app = WebApplication.CreateBuilder(args).Build();

app.MapGet("/health", () => Results.Text("ok"));
app.MapGet("/version", () => new { version = "v2" });
app.MapGet("/loans/{activeLoans:int:min(0)}", (int activeLoans) =>
    new { canBorrow = LoanPolicy.CanBorrow(activeLoans) });

await app.RunAsync();
return 0;
