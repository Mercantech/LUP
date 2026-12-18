using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Emojis;
using Mercantec.Tech.Web.Learning;
using Mercantec.Tech.Web.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Pages.OLC;

public partial class Dashboard
{
    [Inject(Key = "olc-display")] private HttpClient Http { get; set; } = default!;
    private const string Endpoint = "olc/dashboard";
    private static readonly OlcPanel[] ExtraPanels = [OlcPanel.Next, OlcPanel.Timer, OlcPanel.Qr, OlcPanel.Tip, OlcPanel.Quote];
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private IJSObjectReference? releaseModule, releaseWatcher, themeModule, themeWatcher;
    private int themeMonth;
    private static readonly ThemeDefinition Monthly = new("month", "Følg måneden", "calendar",
        "Brug månedens tema på skærmen og dit LUP-tema resten af året.");
    private DotNetObjectReference<Dashboard>? callbacks;
    private string selectedTheme = Monthly.Id, activeTheme = "", activeThemeId = "";
    private string? screenName;
    private Guid? screenId;
    private DateTimeOffset audioValidUntil;
    private DateTimeOffset nextHeartbeat;
    private bool sendingHeartbeat;
    private (DateOnly Date, int Index, string Name)? plan;
    private ElementReference planDialog;
    private bool openDialog;
    private bool initializing, hosting;

    private readonly CancellationTokenSource stop = new();
    private OlcDashboard? feed;
    private OlcDashboardSession? temporarySession;
    private DateTimeOffset now = DateTimeOffset.UtcNow, received;
    private DateTime LocalNow => HoldTime.Local(now);
    private string code = "";
    private string? error;
    private bool ready, busy, offline, retry;
    private long pageTick;
    private DateTimeOffset nextRefresh, nextPage;
    private OlcDisplaySettings settings = OlcDisplaySettings.Default;
    private DateTimeOffset nextSettings, quoteValidUntil;
    private bool fetchingSettings, settingsReady;
    private long appliedTheme = -1;
    private DateTimeOffset celebrateUntil, waveUntil;

    protected override async Task OnInitializedAsync()
    {
        await Refresh(false);
        if (!stop.IsCancellationRequested) _ = TickAsync(stop.Token);
    }

    private async Task TickAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                var utc = DateTimeOffset.UtcNow;
                if (feed is not null)
                {
                    now = feed.Now + (utc - received);
                    // Use the server clock even when the display is offline or set to a different time.
                    if (temporarySession is { } session && now >= session.ExpiresAt)
                    {
                        LockScreen();
                        StateHasChanged();
                        continue;
                    }
                    if (plan is null && utc >= nextPage)
                    {
                        pageTick++;
                        nextPage = utc.AddSeconds(settings.PageSeconds);
                    }
                    if (!fetchingSettings && utc >= nextSettings) _ = PollSettingsAsync();
                    if (!sendingHeartbeat && utc >= nextHeartbeat && themeWatcher is not null &&
                        settingsReady && appliedTheme == settings.Revision && activeThemeId.Length > 0)
                        _ = ReportScreenAsync(themeWatcher, ct);
                    StateHasChanged();
                }
                if ((feed is not null || retry) && !busy && utc >= nextRefresh)
                    _ = PollAsync();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    // Report the theme and revision actually displayed, including any local override.
    // A missed report must never interrupt the schedule or the next settings poll.
    private async Task ReportScreenAsync(IJSObjectReference watcher, CancellationToken ct)
    {
        sendingHeartbeat = true;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            var size = await watcher.InvokeAsync<int[]?>("displaySize", timeout.Token);
            if (size is not [> 0, > 0] || appliedTheme != settings.Revision) return;
            nextHeartbeat = DateTimeOffset.UtcNow.AddSeconds(15);
            var ping = new OlcHeartbeat(activeThemeId, appliedTheme, size[0], size[1]);
            using var response = await SendDisplayAsync("/heartbeat", timeout.Token, ping);
            if (response.IsSuccessStatusCode)
            {
                var screen = await response.Content.ReadFromJsonAsync<OlcScreen>(timeout.Token);
                if (ct.IsCancellationRequested || feed is null) return;
                screenId = screen?.Id;
                screenName = screen?.Name;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or JSException or ObjectDisposedException)
        {
            // The screen list expires stale sessions independently.
        }
        finally { sendingHeartbeat = false; }
    }

    private async Task PollAsync()
    {
        await Refresh(false);
        if (!stop.IsCancellationRequested) StateHasChanged();
    }

    // Keep the five-second control loop independent from Graph and Dokploy.
    // A temporary settings outage must not reset the running display.
    private async Task PollSettingsAsync()
    {
        fetchingSettings = true;
        nextSettings = DateTimeOffset.UtcNow.AddSeconds(5);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            using var response = await SendDisplayAsync("/settings", timeout.Token);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            {
                LockScreen();
                if (!stop.IsCancellationRequested) StateHasChanged();
                return;
            }
            response.EnsureSuccessStatusCode();
            var fresh = await response.Content.ReadFromJsonAsync<OlcDisplaySettings>(timeout.Token);
            if (fresh is null || stop.IsCancellationRequested || feed is null) return;
            // Today's selection is independent of the layout revision. Even an
            // unchanged response confirms that the quote is still published.
            if (fresh.QuoteUnavailable && fresh.Visible(OlcPanel.Quote))
                fresh = fresh with { Quote = settings.Quote };
            else
                quoteValidUntil = now + OlcSource<DailyQuoteToday>.MaxAge;
            // Keep the display running on cached data, but never leave a speaker
            // playing indefinitely if the teacher's stop command cannot reach it.
            audioValidUntil = DateTimeOffset.UtcNow.AddSeconds(20);
            if (settingsReady && fresh == settings) return;
            // The API trims the deployment feed to the published selection. Fetch it
            // immediately when that selection changes, even if a refresh is in flight.
            var reload = settingsReady && (fresh.ShowDeployments != settings.ShowDeployments ||
                fresh.DeploymentCount != settings.DeploymentCount || fresh.ShowCommitMessages != settings.ShowCommitMessages);
            if (!settingsReady || reload || fresh.PageSeconds != settings.PageSeconds ||
                fresh.ScheduleCount != settings.ScheduleCount || fresh.ShowSchedule != settings.ShowSchedule ||
                OlcLayout.Resolve(fresh) != OlcLayout.Resolve(settings))
            {
                pageTick = 0;
                nextPage = DateTimeOffset.UtcNow.AddSeconds(fresh.PageSeconds);
            }
            settings = fresh;
            settingsReady = true;
            if (!settings.ShowSchedule) plan = null;
            if (reload)
            {
                nextRefresh = DateTimeOffset.UtcNow;
                if (!busy) _ = PollAsync();
            }
            StateHasChanged();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            // Retry on the next tick. A timed announcement still expires locally.
        }
        finally { fetchingSettings = false; }
    }

    // Screens have display access, but no account or access to the full emoji library.
    private async Task<IReadOnlyList<CustomEmojiItem>> LoadMessageEmojis()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            using var response = await SendDisplayAsync("/message-emojis", timeout.Token);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<CustomEmojiItem[]>(timeout.Token) ?? [];
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            throw new EmojiException("Beskedens emojis kunne ikke hentes.");
        }
    }

    private Task Unlock() => Refresh(true);

    [JSInvokable]
    public async Task DisplayReplaced()
    {
        // The parent owns the release watcher for the lifetime of this route.
        // Only the currently visible Blazor view should keep polling the feed.
        hosting = true;
        stop.Cancel();
        feed = null;
        StateHasChanged();
        await StopWatcher(themeWatcher);
        themeWatcher = null;
    }

    [JSInvokable]
    public void ThemeChanged(string choice, string active)
    {
        selectedTheme = choice;
        activeThemeId = active;
        activeTheme = ThemeCatalog.Find(active).Name;
        nextHeartbeat = default;
        StateHasChanged();
    }

    private async Task ChooseTheme(string value)
    {
        if (themeWatcher is not null) await themeWatcher.InvokeVoidAsync("select", value);
    }

    private void OpenPlan(DateOnly date, int index, string name)
    {
        plan = (date, index, name);
        openDialog = true;
    }

    [JSInvokable]
    public void PlanClosed()
    {
        plan = null;
        nextPage = DateTimeOffset.UtcNow.AddSeconds(settings.PageSeconds);
        StateHasChanged();
    }

    private OlcClass? SelectedClass(OlcDay? day) =>
        plan is { } p && day?.Date == p.Date && day.Classes.ElementAtOrDefault(p.Index) is { } row && row.Name == p.Name
            ? row : null;

    internal static IEnumerable<OlcLesson> Activities(OlcClass row) =>
        row.Lessons ?? new[] { row.Current, row.Next, row.Following }.OfType<OlcLesson>();

    private (int Count, int Size, int Index) Pages(int total, int capacity)
    {
        var count = Math.Max(1, (total + capacity - 1) / capacity);
        // Spread the items evenly. Seven holds at six per page should show four then three.
        return (count, (total + count - 1) / count, (int)(pageTick % count));
    }

    private OlcUpcoming[] FurtherActivities(OlcDay? day, bool upcoming, OlcBox box)
    {
        if (day is null || day.Classes.Length > 2 || box.H < 8) return [];
        // The large rows already show the next one or two activities per hold.
        // Fill spare space with later entries, including the next teaching days.
        return day.Classes.SelectMany(row => Activities(row).Where(l => l.Start > now)
                .Skip(upcoming ? 2 : 1).Select(l => new OlcUpcoming(row.Name, l.Title, l.Start, l.End)))
            .Concat(day.Later ?? []).OrderBy(e => e.Start).Take(Math.Min(3, box.H - 7)).ToArray();
    }

    private string Highlight(OlcDay? day, OlcDeployment[]? deployments, DateOnly today)
    {
        if (day is { Classes.Length: > 0 })
        {
            var days = day.Date.DayNumber - today.DayNumber;
            if (days > 0) return days == 1 ? "Næste aktiviteter i morgen" : $"Næste aktiviteter om {days} dage";
            var count = day.Classes.Count(row => Activities(row).Any(l => l.Start <= now && now < l.End));
            var next = day.Classes.SelectMany(Activities).Where(l => l.Start > now).Min(l => (DateTimeOffset?)l.Start);
            if (next is { } time && (count == 0 || LocalNow.Second % 20 < 10))
                return $"Næste start kl. {HoldTime.Local(time):HH.mm}";
            if (count > 0) return $"{count} hold i gang";
        }
        if (deployments?.FirstOrDefault() is { } change)
            return change.Status == "running" ? $"{change.Service} opdateres" : $"Seneste deployment {Stamp(change.CreatedAt)}";
        return "";
    }

    private static string Interval(OlcLesson lesson) => Interval(lesson.Start, lesson.End);

    private static string Interval(DateTimeOffset from, DateTimeOffset to)
    {
        var start = HoldTime.Local(from);
        var end = HoldTime.Local(to);
        return start.Date == end.Date ? $"{start:HH.mm}–{end:HH.mm}"
            : $"{start:d/M HH.mm}–{end:d/M HH.mm}";
    }

    private static string Length(TimeSpan duration)
    {
        var minutes = Math.Max(1, (int)Math.Ceiling(duration.TotalMinutes));
        if (minutes < 60) return $"{minutes} min.";
        return minutes % 60 == 0 ? $"{minutes / 60} t." : $"{minutes / 60} t. {minutes % 60} min.";
    }

    private string Progress(OlcLesson lesson) => now < lesson.Start
        ? $"Starter om {Length(lesson.Start - now)}"
        : now < lesson.End ? $"{Length(lesson.End - now)} tilbage" : "Afsluttet";

    private static string ActivityLabel(OlcLesson lesson)
    {
        var kind = lesson.Kind switch
        {
            "teaching" => "Undervisning", "workshop" => "Workshop", "exam" => "Prøve", _ => "Fælles aftale"
        };
        return kind + (lesson.AttendanceMode switch
        {
            "home" => " hjemmefra", "online" => " online", "physical" => " med fremmøde", _ => ""
        });
    }

    // This client is shared between pages. Attach the temporary ticket only to
    // this component's dashboard requests, never to the login or to a URL.
    private async Task<HttpResponseMessage> SendDisplayAsync(string path, CancellationToken ct, OlcHeartbeat? ping = null)
    {
        using var request = new HttpRequestMessage(ping is null ? HttpMethod.Get : HttpMethod.Post, Endpoint + path);
        if (ping is not null) request.Content = JsonContent.Create(ping);
        if (temporarySession is { } session)
            request.Headers.Authorization = new("Olc", session.Ticket);
        return await Http.SendAsync(request, ct);
    }

    private async Task<HttpResponseMessage> OpenFeedAsync(string? acceptedCode, CancellationToken ct)
    {
        var response = await SendDisplayAsync("", ct);
        if (acceptedCode is null || response.StatusCode is not (HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized))
            return response;

        // Only retry a successful interactive unlock whose cookie did not come back.
        // Never keep the code for background refreshes or persist the fallback ticket.
        response.Dispose();
        using var login = await Http.PostAsJsonAsync(Endpoint + "?temporary=true", acceptedCode, ct);
        if (login.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            return new HttpResponseMessage(HttpStatusCode.Forbidden);
        login.EnsureSuccessStatusCode();
        temporarySession = await login.Content.ReadFromJsonAsync<OlcDashboardSession>(ct) ?? throw new JsonException();
        return await SendDisplayAsync("", ct);
    }

    private void LockScreen()
    {
        if (feed is not null) error = "Adgangen er udløbet. Indtast koden igen.";
        retry = false;
        temporarySession = null;
        feed = null;
        settingsReady = false;
        plan = null;
        screenName = null;
        screenId = null;
        nextHeartbeat = default;
    }

    private async Task Refresh(bool submit)
    {
        if (busy) return;
        busy = true;
        error = null;
        retry = false;
        nextRefresh = DateTimeOffset.UtcNow.AddSeconds(30);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(16));
        try
        {
            var refreshingDisplay = feed is not null;
            var submittedCode = submit ? code : null;
            if (submittedCode is not null)
            {
                code = "";
                temporarySession = null;
                using var login = await Http.PostAsJsonAsync(Endpoint, submittedCode, timeout.Token);
                if (!login.IsSuccessStatusCode)
                {
                    error = login.StatusCode == HttpStatusCode.Forbidden
                        ? "Forkert kode. Prøv igen." : "Prøv igen om et minut.";
                    return;
                }
            }

            using var response = await OpenFeedAsync(submittedCode, timeout.Token);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            {
                LockScreen();
                if (submit) error = "Koden blev godkendt, men skærmen kunne ikke åbne. Tillad cookies for lup.dk, og genindlæs siden.";
                return;
            }
            response.EnsureSuccessStatusCode();
            var fresh = await response.Content.ReadFromJsonAsync<OlcDashboard>(timeout.Token)
                ?? throw new JsonException();
            // Settings or local expiration may have locked the display during the request.
            if (refreshingDisplay && feed is null) return;
            var current = fresh.Deployments.Data?.FirstOrDefault();
            if (feed is not null && current is { Status: "done" } && current != feed.Deployments.Data?.FirstOrDefault())
                celebrateUntil = fresh.Now.AddSeconds(8);
            if (feed is null || feed.Schedule.Data?.Date != fresh.Schedule.Data?.Date)
            {
                pageTick = 0;
                nextPage = DateTimeOffset.UtcNow.AddSeconds(settings.PageSeconds);
            }
            else if (feed.Schedule.Data is { } previous && fresh.Schedule.Data is { } updated &&
                     !previous.Classes.Select(c => c.Current).SequenceEqual(updated.Classes.Select(c => c.Current)))
                waveUntil = fresh.Now.AddSeconds(8);

            feed = fresh;
            now = fresh.Now;
            received = DateTimeOffset.UtcNow;
            offline = false;
            if (!settingsReady && !fetchingSettings) await PollSettingsAsync();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            offline = true;
            retry = true;
            error = "Forbindelsen mangler. Vi prøver igen automatisk.";
        }
        finally
        {
            ready = true;
            busy = false;
        }
    }

    private T? Visible<T>(OlcSource<T> source) where T : class => source.Expired(now) ? null : source.Data;

    private string Health(OlcDashboard snapshot)
    {
        List<string> messages = [];
        if (temporarySession is { } session)
        {
            var expiry = HoldTime.Local(session.ExpiresAt);
            messages.Add($"Midlertidig adgang til {expiry:dd.MM} kl. {expiry:HH.mm} · Tillad cookies for at huske skærmen");
        }
        void Check<T>(string label, OlcSource<T> source) where T : class
        {
            if (source.Expired(now)) messages.Add($"{label} utilgængelig");
            else if (offline || source.Stale) messages.Add($"{label} sidst opdateret {Stamp(source.UpdatedAt)}");
        }
        if (settings.ShowSchedule || settings.Visible(OlcPanel.Next)) Check("Holdplan", snapshot.Schedule);
        if (settings.ShowTeachers)
        {
            Check("Kasper", snapshot.Kasper);
            Check("Mathias", snapshot.Mathias);
        }
        if (settings.ShowDeployments) Check("Dokploy", snapshot.Deployments);
        return messages.Count == 0 ? "" : string.Join("  •  ", messages);
    }

    private static string DayLabel(DateOnly date, int? currentYear = null)
    {
        var label = date.ToString(currentYear is not null && currentYear != date.Year ? "dddd d. MMMM yyyy" : "dddd d. MMMM", Danish);
        return Danish.TextInfo.ToUpper(label[..1]) + label[1..];
    }

    private string ReturnLabel(DateTimeOffset value)
    {
        var time = HoldTime.Local(value);
        var days = (time.Date - LocalNow.Date).Days;
        var day = days switch
        {
            0 => "i dag", 1 => "i morgen", < 7 => time.ToString("dddd", Danish), _ => time.ToString("d/M", Danish)
        };
        return $"Tilbage {day} kl.\u00a0{time:HH.mm}";
    }

    private string Stamp(DateTimeOffset? time) => time is not { } at ? "—"
        : HoldTime.Local(at).ToString(HoldTime.Local(at).Date == LocalNow.Date ? "HH.mm" : "dd/MM HH.mm", Danish);

    private string Duration(OlcDeployment item)
    {
        var ended = item.Status == "running" ? now : item.FinishedAt;
        if (ended is not { } end || item.StartedAt is not { } start || end < start) return "";
        var length = end - start;
        if (item.Status == "running") return $"{(int)length.TotalMinutes}:{length.Seconds:00}";
        return length.TotalMinutes >= 1 ? $"{(int)length.TotalMinutes} min." : $"{length.Seconds} sek.";
    }

    private string Lupp => now < waveUntil ? "wave" : LocalNow.Second is >= 51 and < 56 ? "curious" : activeThemeId switch
    {
        "christmas" => "happy", "newyear" => "newyear", "arcade" => "controller",
        "hacker" => "fix", "birthday" => "celebration", "valentine" => "thank-you",
        "easter" => "surprised", _ => "encouragement"
    };
    private string? ThemeIcon => activeThemeId is "" or "light" or "system" or "dark" ? null : ThemeCatalog.Find(activeThemeId).Icon;
    private string Bird(OlcDeployment[]? items) => now < celebrateUntil ? "celebration" : items?.FirstOrDefault()?.Status switch
    {
        "running" => "review", "error" => "try-again", _ => "commit-message"
    };

    private static string Status(string state) => state switch
    {
        "done" => "Færdig", "running" => "I gang", "queued" => "I kø",
        "error" => "Fejlet", "cancelled" => "Annulleret", _ => "Ukendt"
    };

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (initializing || stop.IsCancellationRequested) return;
        initializing = true;
        try
        {
            if (themeWatcher is null)
            {
                callbacks ??= DotNetObjectReference.Create(this);
                themeModule ??= await Js.InvokeAsync<IJSObjectReference>("import", "./js/olc-theme.js?v=4");
                themeWatcher = await themeModule.InvokeAsync<IJSObjectReference>("mount", LocalNow.Month, callbacks);
                themeMonth = LocalNow.Month;
            }
            if (settingsReady && settings.Revision != appliedTheme)
            {
                var target = settings;
                await themeWatcher.InvokeVoidAsync("remote", target.Theme, target.Revision);
                appliedTheme = target.Revision;
                StateHasChanged();
            }
            if (themeMonth != LocalNow.Month)
            {
                await themeWatcher.InvokeVoidAsync("monthChanged", LocalNow.Month);
                themeMonth = LocalNow.Month;
            }
            if (plan is not null)
            {
                if (feed is null || SelectedClass(Visible(feed.Schedule)) is null)
                    PlanClosed();
                else if (openDialog)
                {
                    await themeWatcher.InvokeVoidAsync("showPlan", planDialog);
                    openDialog = false;
                }
            }
            // The seamless release swap loads a new frame, which needs the cookie.
            if (feed is not null && temporarySession is null && releaseWatcher is null)
            {
                releaseModule ??= await Js.InvokeAsync<IJSObjectReference>("import", "./js/olc-release.js?v=2");
                releaseWatcher = await releaseModule.InvokeAsync<IJSObjectReference>("watchRelease", callbacks);
            }
            if (feed is null && releaseWatcher is not null)
            {
                await StopWatcher(releaseWatcher);
                releaseWatcher = null;
            }
        }
        catch (JSException) { /* Keep the display usable during a network interruption. */ }
        finally { initializing = false; }
    }

    private static async Task StopWatcher(IJSObjectReference? watcher)
    {
        if (watcher is null) return;
        await watcher.InvokeVoidAsync("dispose");
        await watcher.DisposeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        stop.Dispose();
        temporarySession = null;
        try
        {
            await StopWatcher(releaseWatcher);
            await StopWatcher(themeWatcher);
            if (releaseModule is not null) await releaseModule.DisposeAsync();
            if (themeModule is not null) await themeModule.DisposeAsync();
        }
        catch (JSDisconnectedException) { }
        finally { callbacks?.Dispose(); }
    }
}
