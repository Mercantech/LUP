using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;

namespace Mercantec.Tech.Web.Easter;

public sealed class EasterHuntClient(HttpClient http, AuthService auth)
{
    public Task<EasterHuntSummary> SummaryAsync(string subject, CancellationToken ct = default) =>
        SendAsync<EasterHuntSummary>(HttpMethod.Get, "easter-hunt", subject, ct);
    public Task<EasterSpawn> EncounterAsync(string subject, CancellationToken ct = default) =>
        SendAsync<EasterSpawn>(HttpMethod.Post, "easter-hunt/encounter", subject, ct);
    public Task<EasterClaim> ClaimAsync(string subject, Guid id, CancellationToken ct = default) =>
        SendAsync<EasterClaim>(HttpMethod.Post, $"easter-hunt/encounters/{id:D}/claim", subject, ct);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, string subject, CancellationToken ct)
    {
        CheckAccount(subject);
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add(ProfileNameRules.SubjectHeader, subject);
        using var response = await http.SendAsync(request, ct);
        CheckAccount(subject);
        if (!response.IsSuccessStatusCode)
        {
            ApiError? error = null;
            try { error = await response.Content.ReadFromJsonAsync<ApiError>(ct); }
            catch (JsonException) { }
            throw new EasterHuntException(error?.Error == "egg_expired" ? "Ægget er udløbet. Der dukker snart et nyt op."
                : response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ? "Log ind for at gemme dine æg."
                : error?.Error == "account_changed" ? "Kontoen er skiftet. Vent på et æg til din egen konto."
                : "Ægget kunne ikke gemmes. Tjek forbindelsen, og prøv igen.", error?.Error == "egg_expired");
        }
        var result = await response.Content.ReadFromJsonAsync<T>(ct)
            ?? throw new EasterHuntException("Svaret fra jagten mangler. Prøv igen.");
        CheckAccount(subject);
        return result;
    }
    private void CheckAccount(string expected)
    {
        if (!auth.IsAuthenticated || string.IsNullOrEmpty(expected) || auth.Subject != expected)
            throw new EasterHuntException("Kontoen er skiftet. Vent på et æg til din egen konto.");
    }
    private sealed record ApiError(string? Error);
}

public sealed class EasterHuntException(string message, bool expired = false) : Exception(message)
{
    public bool Expired { get; } = expired;
}
