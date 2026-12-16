using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Activity;
using Mercantec.Tech.Web.Auth;

namespace Mercantec.Tech.Web;

/// <summary>One student's reward inbox. Only the server can change the balances.</summary>
public sealed class QuestRewardState : IDisposable
{
    private readonly HttpClient _http;
    private readonly AuthService _auth;
    private readonly AuthRedirect _redirect;
    private readonly ViewAsStudentContext _preview;
    private readonly ActionCenterChanges? _changes;
    private readonly HashSet<Guid> _dismissed = [];
    private CancellationTokenSource _account = new();
    private Guid? _subject;
    private bool _reading, _again, _disposed;
    private int _revision;

    public QuestRewardOverviewDto? Overview { get; private set; }
    public Guid? Claiming { get; private set; }
    public Guid? FailedClaim { get; private set; }
    public string? ClaimError { get; private set; }
    public bool Unavailable { get; private set; }
    public string? Announcement { get; private set; }
    public QuestRewardDto? Notice => Overview?.Pending.FirstOrDefault(x => !_dismissed.Contains(x.QuestId));
    public event Action? Changed;

    public QuestRewardState(HttpClient http, AuthService auth, AuthRedirect redirect, ViewAsStudentContext preview,
        ActionCenterChanges? changes = null)
    {
        _http = http;
        _auth = auth;
        _redirect = redirect;
        _preview = preview;
        _changes = changes;
        _subject = CurrentStudent;
        auth.AuthStateChanged += AccountChanged;
        preview.Changed += AccountChanged;
        if (changes is not null) changes.Changed += Invalidate;
    }

    private Guid? CurrentStudent => _auth.IsAuthenticated && !_preview.IsActive &&
        !_redirect.ShowsTeacherChrome && Guid.TryParse(_auth.Subject, out var sub) ? sub : null;

    public bool IsPending(Guid questId) => Overview?.Pending.Any(x => x.QuestId == questId) == true;

    public void DismissNotices()
    {
        if (Notice is null) return;
        foreach (var item in Overview!.Pending) _dismissed.Add(item.QuestId);
        Changed?.Invoke();
    }

    private void AccountChanged()
    {
        if (_subject == CurrentStudent) return;
        _subject = CurrentStudent;
        ++_revision;
        var previous = _account;
        _account = new();
        _reading = _again = Unavailable = false;
        Overview = null;
        Announcement = ClaimError = null;
        Claiming = FailedClaim = null;
        _dismissed.Clear();
        previous.Cancel();
        previous.Dispose();
        Changed?.Invoke();
        Invalidate();
    }

    private void Invalidate()
    {
        if (_reading || Claiming.HasValue) _again = true;
        else _ = RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        if (_disposed || _subject is not Guid sub || _reading || Claiming.HasValue) return;
        _reading = true;
        var revision = _revision;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(_account.Token);
        request.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            var data = await _http.GetFromJsonAsync<QuestRewardOverviewDto>("quest-rewards/me", request.Token);
            if (revision != _revision || _disposed) return;
            Accept(data, sub);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            if (revision == _revision && !_disposed) Unavailable = true;
        }
        finally
        {
            if (!_disposed && revision == _revision)
            {
                _reading = false;
                Changed?.Invoke();
                RefreshIfChanged();
            }
        }
    }

    private void Accept(QuestRewardOverviewDto? data, Guid sub)
    {
        if (sub != CurrentStudent || data?.UserSub != sub || data.Pending is null || data.ClaimedQuestIds is null)
            throw new JsonException("Invalid reward overview.");
        Overview = data;
        Unavailable = false;
        if (FailedClaim is Guid failed && !IsPending(failed)) FailedClaim = null;
    }

    public async Task ClaimAsync(Guid id, Func<QuestRewardDto, Task> celebrate)
    {
        if (_disposed || Claiming.HasValue || _subject is not Guid sub ||
            Overview?.Pending.FirstOrDefault(x => x.QuestId == id) is not { } reward) return;
        // A read started before the claim must never restore the old balance.
        var revision = ++_revision;
        _reading = false;
        Claiming = id;
        FailedClaim = null;
        Announcement = ClaimError = null;
        Changed?.Invoke();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(_account.Token);
        request.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, $"quest-rewards/{id:D}/claim");
            message.Headers.Add("X-LUP-Reward-Subject", sub.ToString("D"));
            using var response = await _http.SendAsync(message, request.Token);
            if (response.StatusCode == System.Net.HttpStatusCode.Conflict)
            {
                var error = await response.Content.ReadFromJsonAsync<JsonElement>(request.Token);
                if (revision == _revision && !_disposed && error.ValueKind == JsonValueKind.Object &&
                    error.TryGetProperty("error", out var code) && code.ValueEquals("wallet_limit"))
                {
                    FailedClaim = id;
                    ClaimError = "Din pung er fuld. Brug lidt guld, og indløs igen.";
                    return;
                }
            }
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<QuestRewardClaimDto>(request.Token);
            if (_disposed || revision != _revision) return;
            if (result?.Overview?.UserSub != sub || result.Overview.ClaimedQuestIds?.Contains(id) != true)
                throw new JsonException("Invalid reward receipt.");
            if (result.Claimed) await celebrate(reward);
            if (_disposed || revision != _revision) return;
            Accept(result.Overview, sub);
            Announcement = result.Claimed
                ? $"{reward.Title} er indløst. Du fik {reward.Gold} guld og {reward.Xp} XP."
                : "Belønningen er allerede indløst.";
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            if (!_disposed && revision == _revision)
            {
                FailedClaim = id;
                ClaimError = "Kunne ikke bekræfte belønningen. Prøv igen.";
                _again = true; // The server might have committed before the connection was interrupted.
            }
        }
        finally
        {
            if (!_disposed && revision == _revision)
            {
                Claiming = null;
                Changed?.Invoke();
                RefreshIfChanged();
            }
        }
    }

    private void RefreshIfChanged()
    {
        if (!_again) return;
        _again = false;
        _ = RefreshAsync();
    }

    public void Dispose()
    {
        _disposed = true;
        _auth.AuthStateChanged -= AccountChanged;
        _preview.Changed -= AccountChanged;
        if (_changes is not null) _changes.Changed -= Invalidate;
        _account.Cancel();
        _account.Dispose();
    }
}
