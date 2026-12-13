using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Integrations.Samspil;

public sealed class SamspilClient(HttpClient http)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    // Only the deployment may set the trusted destination of the Mercantec bearer.
    internal static void Configure(HttpClient client, string? origin)
    {
        if (Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
            uri.IsWellFormedOriginalString() && uri.UserInfo.Length == 0 && uri.PathAndQuery == "/" && uri.Fragment.Length == 0)
            client.BaseAddress = uri;
        client.Timeout = TimeSpan.FromSeconds(6);
        client.MaxResponseContentBufferSize = 4096;
    }

    public async Task<SamspilResult?> GetAsync(AuthenticationHeaderValue bearer, CancellationToken ct)
    {
        if (http.BaseAddress is null)
            throw new HttpRequestException("Samspil origin unavailable.");

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/me/profile-summary");
        request.Headers.Authorization = bearer;
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        var summary = JsonSerializer.Deserialize<Summary>(await response.Content.ReadAsByteArrayAsync(ct), JsonOptions);
        if (summary is null || summary.Result is { } result &&
            (!SamspilResult.IsValidCode(result.Code) || result.Length is < 30 or > 150 || result.CreatedAt == default))
            throw new JsonException("Invalid Samspil summary.");
        return summary.Result;
    }

    private sealed record Summary([property: JsonRequired] SamspilResult? Result);
}
