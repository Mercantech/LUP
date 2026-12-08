using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Games;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Components;

public partial class BirthdayCakeGame
{
    private IJSObjectReference? _module;
    private IJSObjectReference? _controller;
    private DotNetObjectReference<BirthdayCakeGame>? _bridge;
    private bool _disposed, _ready, _saving, _rankingLoading, _profileSaving;
    private int _accountVersion, _runVersion, _rankingVersion;
    private string? _accountSubject, _runOwner, _rankingMessage;
    private Guid? _runId;
    private ArcadeGameLeaderboard? _leaderboard;
    private CancellationTokenSource _accountLifetime = new();
    private string? CurrentSubject => Auth.IsInitialized && Auth.IsAuthenticated && !ViewAs.IsActive
        && !string.IsNullOrWhiteSpace(Auth.Subject) ? Auth.Subject : null;

    protected override void OnInitialized()
    {
        _accountSubject = CurrentSubject;
        Auth.AuthStateChanged += OnAccountChanged;
        ViewAs.Changed += OnAccountChanged;
    }

    [JSInvokable]
    public async Task<ArcadeGameStart?> BeginArcadeRun(string game)
    {
        if (_disposed || game != "cake") return null;
        _runId = null; _runOwner = null; _saving = false; _rankingMessage = null;
        var runVersion = ++_runVersion;
        var version = _accountVersion;
        var subject = CurrentSubject;
        if (subject is null) return null;
        using var lifetime = RequestLifetime();
        try
        {
            var run = await ArcadeClient.BeginAsync("cake", subject, lifetime.Token);
            if (!IsCurrent(subject, version) || _runVersion != runVersion) return null;
            _runId = run.Id; _runOwner = subject;
            return run;
        }
        catch (Exception error) when (IsScoreError(error))
        {
            if (IsCurrent(subject, version) && _runVersion == runVersion) _rankingMessage = ScoreMessage(error);
            return null;
        }
        finally { if (IsCurrent(subject, version) && _runVersion == runVersion) StateHasChanged(); }
    }

    [JSInvokable]
    public async Task<ArcadeSaveFeedback?> SaveArcadeRun(string game, string id, ArcadeGameFinish replay)
    {
        var subject = CurrentSubject;
        var version = _accountVersion;
        if (_disposed || game != "cake" || _saving || subject is null || subject != _runOwner
            || !Guid.TryParse(id, out var runId) || _runId != runId || replay is null) return null;
        var runVersion = _runVersion;
        var previousKnown = _leaderboard is not null;
        var previous = _leaderboard?.Me ?? _leaderboard?.Points.FirstOrDefault(entry => entry.IsMe);
        _saving = true;
        using var lifetime = RequestLifetime();
        try
        {
            var result = await ArcadeClient.FinishAsync("cake", runId, replay, subject, lifetime.Token);
            if (!IsCurrent(subject, version) || _runVersion != runVersion || _runId != runId) return null;
            _runId = null; _runOwner = null;
            var refreshed = await LoadLeaderboard(replacePending: true);
            if (!IsCurrent(subject, version) || _runVersion != runVersion) return null;
            var own = refreshed ? _leaderboard?.Me ?? _leaderboard?.Points.FirstOrDefault(entry => entry.IsMe) : null;
            var newBest = previousKnown && (previous is null || result.Score > previous.Score
                || result.Score == previous.Score && result.DurationMs < previous.DurationMs);
            _rankingMessage = "Din kage er gemt automatisk på highscore.";
            return new(true, result.Score, result.DurationMs, result.Level, own?.Rank, newBest, false,
                refreshed ? "Din kage er gemt på highscore." : "Din kage er gemt. Ranglisten kunne ikke opdateres endnu.");
        }
        catch (Exception error) when (IsScoreError(error))
        {
            if (!IsCurrent(subject, version) || _runVersion != runVersion || _runId != runId) return null;
            _rankingMessage = ScoreMessage(error);
            return new(false, 0, 0, 0, null, false, error is ArcadeGamesException { NeedsProfileName: true }, _rankingMessage);
        }
        finally
        {
            if (IsCurrent(subject, version) && _runVersion == runVersion) { _saving = false; StateHasChanged(); }
        }
    }

    [JSInvokable]
    public async Task<ArcadeProfileFeedback> SaveArcadeProfileName(string game, string name)
    {
        var subject = CurrentSubject;
        var version = _accountVersion;
        var runVersion = _runVersion;
        bool OwnsRun() => _runId is not null && _runOwner == subject && _runVersion == runVersion;
        if (_disposed || game != "cake" || _profileSaving || subject is null || !OwnsRun())
            return new(false, "Start en ny kage fra din egen konto.");
        if (!ProfileNameRules.TryNormalize(name, out var normalized) || normalized is null || normalized.Contains('@'))
            return new(false, $"Vælg et profilnavn med højst {ProfileNameRules.MaxLength} tegn, som ikke er en mailadresse.");
        _profileSaving = true;
        try
        {
            await ProfileName.EnsureAsync();
            if (!IsCurrent(subject, version) || !OwnsRun()) return new(false, "Kontoen er skiftet. Start en ny kage.");
            var saved = await ProfileName.SaveAsync(normalized);
            if (!IsCurrent(subject, version) || !OwnsRun()) return new(false, "Kontoen er skiftet. Start en ny kage.");
            return saved ? new(true, "Dit profilnavn er gemt.")
                : new(false, ProfileName.SaveError ?? ProfileName.LoadError ?? "Profilnavnet kunne ikke gemmes. Prøv igen.");
        }
        finally { if (IsCurrent(subject, version)) { _profileSaving = false; StateHasChanged(); } }
    }

    [JSInvokable]
    public Task<bool> RefreshArcadeLeaderboard(string game) => game == "cake" ? LoadLeaderboard() : Task.FromResult(false);
    private Task<bool> RefreshLeaderboard() => LoadLeaderboard();
    private async Task<bool> LoadLeaderboard(bool replacePending = false)
    {
        var subject = CurrentSubject;
        var version = _accountVersion;
        if (_disposed || (_rankingLoading && !replacePending) || subject is null) return false;
        var rankingVersion = ++_rankingVersion;
        _rankingLoading = true; _rankingMessage = null; StateHasChanged();
        using var lifetime = RequestLifetime();
        try
        {
            var ranking = await ArcadeClient.LeaderboardAsync("cake", subject, lifetime.Token);
            if (!IsCurrent(subject, version) || _rankingVersion != rankingVersion) return false;
            _leaderboard = ranking;
            return true;
        }
        catch (Exception error) when (IsScoreError(error))
        {
            if (IsCurrent(subject, version) && _rankingVersion == rankingVersion) _rankingMessage = ScoreMessage(error);
            return false;
        }
        finally
        {
            if (IsCurrent(subject, version) && _rankingVersion == rankingVersion) { _rankingLoading = false; StateHasChanged(); }
        }
    }

    private bool IsCurrent(string subject, int version) => !_disposed && _accountVersion == version && CurrentSubject == subject;
    private CancellationTokenSource RequestLifetime()
    {
        var lifetime = CancellationTokenSource.CreateLinkedTokenSource(_accountLifetime.Token);
        lifetime.CancelAfter(TimeSpan.FromSeconds(15));
        return lifetime;
    }
    private static bool IsScoreError(Exception error) => error is ArcadeGamesException or HttpRequestException
        or System.Text.Json.JsonException or OperationCanceledException;
    private static string ScoreMessage(Exception error) => error is ArcadeGamesException ? error.Message
        : "Highscore kunne ikke hentes eller gemmes. Prøv igen.";
    private static string FormatDuration(long milliseconds)
    {
        var seconds = Math.Max(0, milliseconds / 1000);
        return $"{seconds / 60}:{seconds % 60:00},{Math.Max(0, milliseconds % 1000) / 100}";
    }
    private void OnAccountChanged()
    {
        var subject = CurrentSubject;
        _ = InvokeAsync(async () =>
        {
            if (_disposed || _accountSubject == subject) return;
            _accountSubject = subject; _accountVersion++; _runVersion++; _rankingVersion++;
            _accountLifetime.Cancel(); _accountLifetime.Dispose(); _accountLifetime = new();
            _runId = null; _runOwner = null; _leaderboard = null; _rankingMessage = null;
            _saving = false; _profileSaving = false; _rankingLoading = false;
            if (_controller is not null) await _controller.InvokeVoidAsync("accountChanged");
            StateHasChanged();
        });
    }
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;
        _bridge = DotNetObjectReference.Create(this);
        var module = await Js.InvokeAsync<IJSObjectReference>("import", "./js/birthday-cake.js?v=cake-highscore-20261208");
        if (_disposed) { await module.DisposeAsync(); return; }
        _module = module;
        var controller = await module.InvokeAsync<IJSObjectReference>("mount", null, _bridge);
        if (_disposed)
        {
            await controller.InvokeVoidAsync("dispose"); await controller.DisposeAsync(); return;
        }
        _controller = controller; _ready = true; StateHasChanged();
    }
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        Auth.AuthStateChanged -= OnAccountChanged; ViewAs.Changed -= OnAccountChanged;
        _accountLifetime.Cancel(); _accountLifetime.Dispose();
        if (_controller is not null) { await _controller.InvokeVoidAsync("dispose"); await _controller.DisposeAsync(); }
        if (_module is not null) await _module.DisposeAsync();
        _bridge?.Dispose();
    }
}
