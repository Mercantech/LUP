using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;

namespace Mercantec.Tech.Web.Games;

public sealed class ArcadeSnakeClient(HttpClient http, AuthService auth)
{
    private const string Path = "arcade/snake";

    public Task<ArcadeSnakeLeaderboard> LeaderboardAsync(string subject, CancellationToken ct = default) =>
        SendAsync<ArcadeSnakeLeaderboard>(HttpMethod.Get, Path + "/leaderboard", subject, null, ct);

    public Task<ArcadeSnakeStart> BeginAsync(string subject, CancellationToken ct = default) =>
        SendAsync<ArcadeSnakeStart>(HttpMethod.Post, Path + "/runs", subject, null, ct);

    public Task<ArcadeSnakeResult> FinishAsync(Guid runId, ArcadeSnakeFinish replay, string subject, CancellationToken ct = default) =>
        SendAsync<ArcadeSnakeResult>(HttpMethod.Post, $"{Path}/runs/{runId:D}/finish", subject, replay, ct);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, string subject, ArcadeSnakeFinish? replay, CancellationToken ct)
    {
        CheckAccount(subject);
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add(ProfileNameRules.SubjectHeader, subject);
        if (replay is not null) request.Content = JsonContent.Create(replay);
        using var response = await http.SendAsync(request, ct);
        CheckAccount(subject);
        if (!response.IsSuccessStatusCode)
        {
            ApiError? error = null;
            try { error = await response.Content.ReadFromJsonAsync<ApiError>(ct); }
            catch (JsonException) { }
            CheckAccount(subject);
            throw FromError(response.StatusCode, error?.Error);
        }

        var result = await response.Content.ReadFromJsonAsync<T>(ct)
            ?? throw new ArcadeSnakeException("Serveren gav et tomt svar. Prøv igen.");
        CheckAccount(subject);
        return result;
    }

    private void CheckAccount(string expected)
    {
        if (!auth.IsAuthenticated || string.IsNullOrEmpty(expected) || auth.Subject != expected)
            throw new ArcadeSnakeException("Kontoen er skiftet. Start en ny runde fra din egen konto.");
    }

    private static ArcadeSnakeException FromError(HttpStatusCode status, string? error) => error switch
    {
        "display_name_required" => new("Vælg et profilnavn, før du gemmer på highscore.", needsProfileName: true),
        "account_changed" => new("Kontoen er skiftet. Start en ny runde fra din egen konto."),
        "run_expired" or "run_not_found" => new("Runden er udløbet. Start en ny runde for at gemme et resultat."),
        "rules_version_mismatch" => new("Spillet er opdateret. Genindlæs siden, og start en ny runde."),
        "run_already_finished" => new("Runden er allerede gemt. Start en ny runde for at dele et nyt resultat."),
        "invalid_replay" or "replay_too_fast" => new("Runden kunne ikke bekræftes. Start en ny runde, og prøv igen."),
        _ when status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new("Log ind fra din egen konto for at bruge highscore."),
        _ => new("Highscore kunne ikke opdateres. Prøv igen.")
    };

    private sealed record ApiError(string? Error);
}

public sealed class ArcadeSnakeException(string message, bool needsProfileName = false) : Exception(message)
{
    public bool NeedsProfileName { get; } = needsProfileName;
}
