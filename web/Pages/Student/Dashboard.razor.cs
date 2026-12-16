using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Activity;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.Learning;

namespace Mercantec.Tech.Web.Pages.Student;

public partial class Dashboard
{
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private static readonly StringComparer HoldNames = StringComparer.Create(Danish, ignoreCase: true);
    private (string? User, bool Preview, string? LectioId, Guid? Pupil, bool Readable)? _identity;
    private CancellationTokenSource _account = new();
    private DateTimeOffset _now = DateTimeOffset.UtcNow;
    private MyHoldCard[]? _holds;
    private HoldCalendarOverview? _plan;
    private bool _holdsFailed, _calendarFailed, _showAllWork, _disposed;

    private DateOnly Today => DateOnly.FromDateTime(HoldTime.Local(_now));
    private bool CanRead => Auth.IsInitialized && Auth.IsAuthenticated &&
        (Redirect.CurrentAppRole() == AppRole.Elev || ViewAs.IsActive);
    private bool HasAccount => !ViewAs.IsActive || ViewAs.AuthSub.HasValue;
    private bool NoHolds => _holds is { Length: 0 };
    private bool Ready => !HasAccount || NoHolds ||
        ((_holds is not null || _holdsFailed) && (_plan is not null || _calendarFailed)
            && (Actions.Snapshot is not null || Actions.Error is not null));

    private string? PreviewCourse => ViewAs.IsCoursePreview && ViewAs.ReturnUrl is { } path &&
        path.StartsWith("/courses/", StringComparison.Ordinal) ? path : null;

    private string Greeting
    {
        get
        {
            var name = ViewAs.IsActive ? ViewAs.DisplayName : Names.DisplayName ?? Auth.DisplayName;
            var first = name?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            return first is null || first.Contains('@') ? "Mit overblik" : $"Hej, {first}";
        }
    }

    private ActionCenterItem[] WorkItems => ActionCenterPresentation.Ordered(Actions.Items
        .Where(i => i.Kind is "submission" or "quest" or "feedback")
        .Where(i => _holds is null || _holds.Any(h => h.HoldId == i.HoldId)))
        .ToArray();

    private static bool NeedsAttention(ActionCenterItem item) => item.State is "overdue" or "changes-requested";

    private string TaskLabel(ActionCenterItem item)
    {
        if (item.Kind == "feedback") return ActionCenterPresentation.KindLabel(item);
        var label = item.State switch
        {
            "changes-requested" => "Ret din aflevering",
            "overdue" => "Frist overskredet",
            _ => item.Kind == "quest" ? "Valgfri opgave" : "Aflevering"
        };
        if (item.State == "changes-requested" && item.DeadlineUtc < _now) return label;
        if (item.DeadlineUtc is not { } deadline) return label;
        var local = HoldTime.Local(deadline);
        var date = (DateOnly.FromDateTime(local).DayNumber - Today.DayNumber) switch
        {
            0 => "i dag",
            1 => "i morgen",
            _ => local.ToString(local.Year == Today.Year ? "d. MMM" : "d. MMM yyyy", Danish)
        };
        return $"{label} · {date} kl. {local:HH:mm}";
    }

    protected override Task OnInitializedAsync()
    {
        Auth.AuthStateChanged += AccountChanged;
        ViewAs.Changed += AccountChanged;
        Names.Changed += Redraw;
        World.Changed += Redraw;
        Favorites.Changed += Redraw;
        Actions.Changed += Redraw;
        return ChangeAccount();
    }

    private void Redraw() => _ = InvokeAsync(() => { if (!_disposed) StateHasChanged(); });

    private void AccountChanged() => _ = InvokeAsync(async () =>
    {
        if (_disposed) return;
        var loading = ChangeAccount();
        StateHasChanged();
        await loading;
        if (!_disposed) StateHasChanged();
    });

    private Task ChangeAccount()
    {
        var next = (Auth.Subject, ViewAs.IsActive, ViewAs.LectioId, ViewAs.AuthSub, CanRead);
        if (_identity == next) return Task.CompletedTask;
        _identity = next;
        _account.Cancel();
        _account.Dispose();
        _account = new();
        _holds = null;
        _plan = null;
        _holdsFailed = _calendarFailed = _showAllWork = false;
        if (!Auth.IsInitialized) return Task.CompletedTask;
        if (!CanRead)
        {
            Nav.NavigateTo(Auth.IsAuthenticated ? Redirect.PostLoginPath() : Auth.LoginPath());
            return Task.CompletedTask;
        }
        if (!HasAccount) return Task.CompletedTask;
        _now = DateTimeOffset.UtcNow;
        _ = TickAsync(_account.Token);
        if (!ViewAs.IsActive && World.AvatarProfileReady && World.IsAvatarAccount(Auth.Subject))
            _ = World.ReloadAvatarProfileAsync();
        return Task.WhenAll(RetryHolds(), RetryWeek(), Actions.EnsureAsync());
    }

    private async Task TickAsync(CancellationToken ct)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (ct.IsCancellationRequested) return;
                var day = Today;
                _now = DateTimeOffset.UtcNow;
                if (day != Today) await RetryWeek();
                if (!ct.IsCancellationRequested) StateHasChanged();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private async Task RetryHolds()
    {
        _holdsFailed = false;
        var token = _account.Token;
        try
        {
            var url = ViewAs.IsActive ? $"holds/mine?asUser={ViewAs.AuthSub:D}" : "holds/mine";
            var holds = await Http.GetFromJsonAsync<MyHoldCard[]>(url, token) ?? throw new JsonException();
            token.ThrowIfCancellationRequested();
            _holds = holds.Where(h => !h.Archived)
                .OrderByDescending(h => h.IsFavorite)
                .ThenBy(h => h.HoldName, HoldNames).ThenBy(h => h.HoldId).ToArray();
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            if (!token.IsCancellationRequested) _holdsFailed = true;
        }
        if (!token.IsCancellationRequested) StateHasChanged();
    }

    private async Task RetryWeek()
    {
        _calendarFailed = false;
        _plan = null;
        var token = _account.Token;
        var day = Today;
        try
        {
            var plan = await Learning.CalendarOverview(Midnight(day), Midnight(day.AddDays(7)),
                ViewAs.IsActive ? ViewAs.AuthSub : null, token);
            if (plan.Holds is null || plan.Events is null || plan.Deadlines is null) throw new JsonException();
            if (!token.IsCancellationRequested && day == Today) _plan = plan;
        }
        catch (Exception ex) when (ex is LearningException or HttpRequestException or JsonException or OperationCanceledException)
        {
            if (!token.IsCancellationRequested && day == Today) _calendarFailed = true;
        }
        if (!token.IsCancellationRequested) StateHasChanged();
    }

    private static DateTimeOffset Midnight(DateOnly day) =>
        HoldTime.TryUtc(FormattableString.Invariant($"{day:yyyy-MM-dd}T00:00"), out var utc)
            ? utc : throw new InvalidOperationException("Ugyldig dansk dagsgrænse.");

    public void Dispose()
    {
        _disposed = true;
        Auth.AuthStateChanged -= AccountChanged;
        ViewAs.Changed -= AccountChanged;
        Names.Changed -= Redraw;
        World.Changed -= Redraw;
        Favorites.Changed -= Redraw;
        Actions.Changed -= Redraw;
        _account.Cancel();
        _account.Dispose();
    }
}
