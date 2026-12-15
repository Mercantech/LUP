using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Learning;
using Mercantec.Tech.Web.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Pages.OLC;

public partial class Dashboard
{
    [Inject(Key = "olc-display")] private HttpClient Http { get; set; } = default!;
    private const string Endpoint = "olc/dashboard";
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private IJSObjectReference? releaseModule, releaseWatcher, themeModule, themeWatcher;
    private int themeMonth;
    private static readonly ThemeDefinition Monthly = new("month", "Følg måneden", "calendar",
        "Brug månedens tema på skærmen og dit LUP-tema resten af året.");
    private DotNetObjectReference<Dashboard>? callbacks;
    private string selectedTheme = Monthly.Id, activeTheme = "";
    private (DateOnly Date, int Index, string Name)? plan;
    private ElementReference planDialog;
    private bool openDialog;
    private bool initializing, hosting;

    private readonly CancellationTokenSource stop = new();
    private OlcDashboard? feed;
    private DateTimeOffset now = DateTimeOffset.UtcNow, received;
    private DateTime LocalNow => HoldTime.Local(now);
    private string code = "";
    private string? error;
    private bool ready, busy, offline, retry;
    private long pageTick;
    private DateTimeOffset nextRefresh, nextPage;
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
                    if (plan is null && utc >= nextPage)
                    {
                        pageTick++;
                        nextPage = utc.AddSeconds(15);
                    }
                    StateHasChanged();
                }
                if ((feed is not null || retry) && !busy && utc >= nextRefresh)
                    _ = PollAsync();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private async Task PollAsync()
    {
        await Refresh(false);
        if (!stop.IsCancellationRequested) StateHasChanged();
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
        activeTheme = ThemeCatalog.Find(active).Name;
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
        nextPage = DateTimeOffset.UtcNow.AddSeconds(15);
        StateHasChanged();
    }

    private OlcClass? SelectedClass(OlcDay? day) =>
        plan is { } p && day?.Date == p.Date && day.Classes.ElementAtOrDefault(p.Index) is { } row && row.Name == p.Name
            ? row : null;

    private static IEnumerable<OlcLesson> Activities(OlcClass row) =>
        row.Lessons ?? new[] { row.Current, row.Next, row.Following }.OfType<OlcLesson>();

    private static string Interval(OlcLesson lesson)
    {
        var start = HoldTime.Local(lesson.Start);
        var end = HoldTime.Local(lesson.End);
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
            if (submit)
            {
                using var login = await Http.PostAsJsonAsync(Endpoint, code, timeout.Token);
                if (!login.IsSuccessStatusCode)
                {
                    error = login.StatusCode == HttpStatusCode.Forbidden
                        ? "Forkert kode. Prøv igen." : "Prøv igen om et minut.";
                    return;
                }
            }

            using var response = await Http.GetAsync(Endpoint, timeout.Token);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            {
                if (feed is not null || submit) error = "Indtast koden igen for at åbne skærmen.";
                feed = null;
                return;
            }
            response.EnsureSuccessStatusCode();
            var fresh = await response.Content.ReadFromJsonAsync<OlcDashboard>(timeout.Token)
                ?? throw new JsonException();
            var current = fresh.Deployments.Data?.FirstOrDefault();
            if (feed is not null && current is { Status: "done" } && current != feed.Deployments.Data?.FirstOrDefault())
                celebrateUntil = fresh.Now.AddSeconds(8);
            if (feed?.Schedule.Data is not { } previous || previous.Date != fresh.Schedule.Data?.Date)
            {
                pageTick = 0;
                nextPage = DateTimeOffset.UtcNow.AddSeconds(15);
            }
            else if (fresh.Schedule.Data is { } updated &&
                     !previous.Classes.Select(c => c.Current).SequenceEqual(updated.Classes.Select(c => c.Current)))
                waveUntil = fresh.Now.AddSeconds(8);

            feed = fresh;
            now = fresh.Now;
            received = DateTimeOffset.UtcNow;
            offline = false;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            offline = true;
            retry = true;
            error = "Forbindelsen mangler. Vi prøver igen automatisk.";
        }
        finally
        {
            if (submit) code = "";
            ready = true;
            busy = false;
        }
    }

    private T? Visible<T>(OlcSource<T> source) where T : class => source.Expired(now) ? null : source.Data;

    private string Health(OlcDashboard snapshot)
    {
        List<string> messages = [];
        void Check<T>(string label, OlcSource<T> source) where T : class
        {
            if (source.Expired(now)) messages.Add($"{label} utilgængelig");
            else if (offline || source.Stale) messages.Add($"{label} sidst opdateret {Stamp(source.UpdatedAt)}");
        }
        Check("Holdplan", snapshot.Schedule);
        Check("Kasper", snapshot.Kasper);
        Check("Mathias", snapshot.Mathias);
        Check("Dokploy", snapshot.Deployments);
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

    private static string Duration(OlcDeployment item)
    {
        if (item.FinishedAt is not { } end || item.StartedAt is not { } start || end < start) return "";
        var length = end - start;
        return length.TotalMinutes >= 1 ? $"{(int)length.TotalMinutes} min." : $"{length.Seconds} sek.";
    }

    private string Lupp => now < waveUntil ? "wave" : LocalNow.Second is >= 51 and < 56 ? "curious" : "encouragement";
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
                themeModule ??= await Js.InvokeAsync<IJSObjectReference>("import", "./js/olc-theme.js?v=2");
                themeWatcher = await themeModule.InvokeAsync<IJSObjectReference>("mount", LocalNow.Month, callbacks);
                themeMonth = LocalNow.Month;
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
            if (feed is not null && releaseWatcher is null)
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
