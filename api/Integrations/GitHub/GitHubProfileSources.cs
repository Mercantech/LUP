using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mercantec.Tech.Api.Integrations.GitHub;

public sealed class GitHubProfileSources(IHttpClientFactory clients)
{
    public const string AuthClient = "github-profile-auth";
    public const string PublicClient = "github-public-profile";

    public async Task<IReadOnlyDictionary<long, AuthGitHubAccount>> GetLinkedAccountsAsync(
        Guid subject, AuthenticationHeaderValue bearer, CancellationToken ct)
    {
        using var client = clients.CreateClient(AuthClient);
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/me/github-accounts");
        request.Headers.Authorization = bearer;
        using var response = await client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        var links = await response.Content.ReadFromJsonAsync<AuthGitHubLinks>(ct);
        if (links?.Sub != subject || links.Accounts is null)
            throw new JsonException("Unexpected account link response.");

        var verified = new Dictionary<long, AuthGitHubAccount>();
        foreach (var account in links.Accounts)
        {
            if (account is null || account.LinkedAtUtc == default ||
                !long.TryParse(account.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
                id <= 0 || !verified.TryAdd(id, account))
                throw new JsonException("Invalid GitHub account link.");
        }
        return verified;
    }

    public async Task<string?> GetPublicProfileAsync(long id, CancellationToken ct)
    {
        using var client = clients.CreateClient(PublicClient);
        using var response = await client.GetAsync($"user/{id.ToString(CultureInfo.InvariantCulture)}", ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var profile = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (profile.ValueKind != JsonValueKind.Object ||
            !profile.TryGetProperty("id", out var accountId) || accountId.ValueKind != JsonValueKind.Number ||
            !accountId.TryGetInt64(out var actualId) || actualId != id ||
            !profile.TryGetProperty("login", out var login) || login.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(login.GetString()) ||
            (profile.TryGetProperty("name", out var name) && name.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)))
            return null;

        return profile.GetRawText();
    }

    private sealed record AuthGitHubLinks(Guid Sub, List<AuthGitHubAccount?>? Accounts);
    public sealed record AuthGitHubAccount(
        string Id, string? Login, string? Email, [property: JsonRequired] DateTimeOffset LinkedAtUtc, DateTimeOffset? LastUsedAtUtc);
}
