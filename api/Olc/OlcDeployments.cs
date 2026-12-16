using System.Globalization;
using System.Text.Json;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Olc;

public sealed class OlcDeployments(HttpClient http, IConfiguration config)
{
    internal const int MaximumCount = 12;

    public async Task<OlcDeployment[]> ReadAsync(CancellationToken ct)
    {
        var key = config["Olc:DokployApiKey"];
        if (string.IsNullOrWhiteSpace(key) ||
            !Uri.TryCreate(config["Olc:DokployUrl"], UriKind.Absolute, out var source) ||
            (source.Scheme != Uri.UriSchemeHttps && !(source.Scheme == Uri.UriSchemeHttp && source.IsLoopback)) ||
            source.UserInfo.Length != 0 || source.Query.Length != 0 || source.Fragment.Length != 0)
            throw new InvalidOperationException("Dokploy er ikke konfigureret til OLC.");

        using var request = new HttpRequestMessage(HttpMethod.Get,
            source.AbsoluteUri.TrimEnd('/') + "/api/deployment.allCentralized");
        request.Headers.Add("x-api-key", key);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var rows = json.RootElement;
        if (rows.ValueKind == JsonValueKind.Object && rows.TryGetProperty("data", out var data)) rows = data;
        if (rows.ValueKind != JsonValueKind.Array) throw new JsonException("Uventet svar fra Dokploy.");

        // Use the deployment ID only for deduplication. No raw service objects, logs or credentials leave the API.
        Dictionary<string, OlcDeployment> unique = new(StringComparer.Ordinal);
        foreach (var row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object) throw new JsonException("Ugyldig udrulning i Dokploy.");
            var id = Text(row, "deploymentId");
            if (string.IsNullOrWhiteSpace(id)) continue;
            var service = ServiceName(row, "compose") ?? ServiceName(row, "application") ?? "Ukendt service";
            unique[id] = new(service, Text(row, "title") ?? "Deployment", Status(Text(row, "status")),
                Date(row, "createdAt"), Date(row, "startedAt"), Date(row, "finishedAt"));
        }
        // Cache a bounded set across all projects. The display's selection is applied after the cache.
        return unique.Values.OrderByDescending(item => item.CreatedAt).Take(MaximumCount).ToArray();
    }

    private static string? ServiceName(JsonElement row, string property) =>
        row.TryGetProperty(property, out var service) && service.ValueKind == JsonValueKind.Object
            ? Text(service, "name") ?? Text(service, "appName")
            : null;

    private static string? Text(JsonElement obj, string property) =>
        obj.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static DateTimeOffset? Date(JsonElement row, string property) =>
        DateTimeOffset.TryParse(Text(row, property), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
            ? time : null;

    private static string Status(string? status) => status?.ToLowerInvariant() switch
    {
        "done" or "success" => "done",
        "running" or "in_progress" or "building" => "running",
        "queued" or "pending" => "queued",
        "error" or "failed" => "error",
        "cancelled" or "canceled" => "cancelled",
        _ => "unknown"
    };
}
