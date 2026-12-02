using System.Net.Http.Json;
using Mercantec.Tech.Contracts;
using Microsoft.Extensions.Caching.Memory;

namespace Mercantec.Tech.Api.Learning;

public sealed class MaalpindeClient(HttpClient http, IMemoryCache cache)
{
    internal const string Path = "uddannelser/1205/programmering?ikraft=latest";

    public async Task<MaalpindeCatalog?> TryGetAsync(CancellationToken ct)
    {
        try { return await GetAsync(ct); }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or InvalidDataException
            || ex is OperationCanceledException && !ct.IsCancellationRequested) { return null; }
    }

    public async Task<MaalpindeCatalog> GetAsync(CancellationToken ct)
    {
        if (cache.TryGetValue<MaalpindeCatalog>(Path, out var saved) && saved is not null) return saved;
        var catalog = await http.GetFromJsonAsync<MaalpindeCatalog>(Path, ct);
        if (catalog is not { RegelgrundlagsId: > 0, Fag.Length: > 0 } || string.IsNullOrWhiteSpace(catalog.IkraftTraedelsesdato))
            throw new InvalidDataException("Målpindekataloget er ufuldstændigt.");
        var subjects = catalog.Fag.Where(f => f.Maalpinde is { Length: > 0 })
            .OrderBy(f => f.Betegnelse, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("da-DK"), true)).ToArray();
        return cache.Set(Path, catalog with { Fag = subjects }, TimeSpan.FromMinutes(30));
    }
}
