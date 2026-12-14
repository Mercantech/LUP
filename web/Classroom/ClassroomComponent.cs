using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.Learning;
using Microsoft.AspNetCore.Components;

namespace Mercantec.Tech.Web.Classroom;

public abstract class ClassroomComponent : ComponentBase, IDisposable
{
    [Inject] protected HttpClient Http { get; set; } = null!;
    [Inject] protected AuthService Auth { get; set; } = null!;
    [Inject] protected ViewAsStudentContext ViewAs { get; set; } = null!;
    [Inject] protected NavigationManager Nav { get; set; } = null!;
    private readonly CancellationTokenSource _life = new();
    protected CancellationToken Lifetime => _life.Token;
    private string? _subject;
    protected bool Busy { get; private set; }
    protected string? Error { get; set; }
    protected string? Notice { get; set; }

    protected override void OnInitialized() => _subject = Auth.Subject;

    protected async Task Run(Func<CancellationToken, Task> action)
    {
        if (Busy || _life.IsCancellationRequested || !Auth.IsAuthenticated || ViewAs.IsActive || Auth.Subject != _subject) return;
        Busy = true;
        Error = Notice = null;
        try { await action(_life.Token); }
        catch (OperationCanceledException) when (_life.IsCancellationRequested) { }
        catch (ClassroomException ex) { Error = ex.Message; }
        catch (LearningException ex) { Error = ex.Message; }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException)
        {
            Error = "GitHub-oplysningerne kunne ikke hentes. Prøv igen.";
        }
        finally { Busy = false; }
    }

    protected async Task<T?> Request<T>(HttpMethod method, string path, CancellationToken ct, object? body = null, bool classroom = true)
    {
        ct.ThrowIfCancellationRequested();
        if (Auth.Subject != _subject || ViewAs.IsActive) throw new ClassroomException("Kontoen er skiftet. Åbn siden igen.");
        using var request = new HttpRequestMessage(method, classroom ? "github-classroom/" + path : path);
        request.Headers.Add(ProfileNameRules.SubjectHeader, _subject);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await Http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            string? detail = null;
            try
            {
                var problem = await response.Content.ReadFromJsonAsync<Problem>(ct);
                detail = problem?.Message ?? problem?.Detail ?? problem?.Error;
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException) { }
            throw new ClassroomException(detail ?? (response.StatusCode switch
            {
                HttpStatusCode.Forbidden => "Din konto har ikke adgang til denne GitHub-opgave.",
                HttpStatusCode.NotFound => "GitHub-opgaven eller invitationen findes ikke længere.",
                HttpStatusCode.Conflict => "Oplysningerne er ændret. Opdater siden, og prøv igen.",
                _ => "Handlingen kunne ikke gennemføres. Kontrollér GitHub-oplysningerne, og prøv igen."
            }));
        }
        if (response.StatusCode == HttpStatusCode.NoContent) return default;
        var data = await response.Content.ReadFromJsonAsync<T>(ct);
        ct.ThrowIfCancellationRequested();
        return data;
    }

    protected async Task<GitHubAccountSummary[]> Accounts(CancellationToken ct)
    {
        var state = await Request<GitHubProfileState>(HttpMethod.Post, "me/github/sync", ct, classroom: false);
        return state?.Accounts.ToArray() ?? [];
    }

    protected static string AccountLabel(GitHubAccountSummary account) =>
        string.IsNullOrWhiteSpace(account.Login) ? $"GitHub-konto #{account.Id}" : "@" + account.Login;

    protected static string? RepoUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var repo) && repo.Scheme == Uri.UriSchemeHttps &&
        string.IsNullOrEmpty(repo.UserInfo) && repo.IsDefaultPort && repo.Host == "github.com" ? repo.AbsoluteUri : null;

    protected static string Status(string? state) => state switch
    {
        "active" or "ready" => "Klar", "pending" or "provisioning" => "Oprettes",
        "failed" => "Fejlet", "reopened" => "Genåbnet", null => "Ikke accepteret", _ => state
    };

    public void Dispose() { _life.Cancel(); _life.Dispose(); }
    private sealed record Problem(string? Message, string? Detail, string? Error);
    protected sealed class ClassroomException(string message) : Exception(message);
}
