using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Pages;

public partial class ProjectDeployments : IDisposable
{
    internal const string Api = "projects/deployments";
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");

    [Inject] private HttpClient Http { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private AuthService Auth { get; set; } = default!;
    [Inject] private ViewAsStudentContext ViewAs { get; set; } = default!;
    [SupplyParameterFromQuery(Name = "q")] public string? Query { get; set; }
    [SupplyParameterFromQuery(Name = "hold")] public string? Hold { get; set; }
    [SupplyParameterFromQuery(Name = "vis")] public string? Filter { get; set; }

    private readonly HashSet<string> _open = [];
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _request;
    private (string? Subject, bool SignedIn, bool Preview) Account => (Auth.Subject, Auth.IsAuthenticated, ViewAs.IsActive);
    private (string? Subject, bool SignedIn, bool Preview) _account;
    private DeploymentOverview? _overview;
    private bool _busy, _failed;
    private int _revision;
    private string? _feedback;
    private Row[] _rows = [], _visible = [];
    private string[] _holds = [];
    private DeploymentProject[] _choices = [];
    private ElementReference _screen;
    private readonly Dictionary<string, ElementReference> _targets = [];
    private bool _screenError;
    private string? _focusService;

    private bool Manage => _overview?.CanManage == true && !ViewAs.IsActive;
    private bool Filtered => !string.IsNullOrWhiteSpace(Query) || !string.IsNullOrEmpty(Hold) || !string.IsNullOrEmpty(Filter);
    private int _unassigned => _rows.Count(row => row.Project.ProjectId == null);

    protected override Task OnInitializedAsync()
    {
        Auth.AuthStateChanged += AccountChanged;
        ViewAs.Changed += AccountChanged;
        _account = Account;
        _ = PollAsync(_lifetime.Token);
        return LoadAsync();
    }

    protected override void OnParametersSet() => ApplyFilters();

    private void AccountChanged() => _ = InvokeAsync(async () =>
    {
        if (_lifetime.IsCancellationRequested || _account == Account) return;
        _account = Account;
        _request?.Cancel();
        _open.Clear();
        _targets.Clear();
        _focusService = null;
        _feedback = null;
        _overview = null;
        _rows = _visible = [];
        _choices = [];
        _holds = [];
        _busy = _failed = false;
        StateHasChanged();
        await LoadAsync();
        if (!_lifetime.IsCancellationRequested) StateHasChanged();
    });

    private async Task PollAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            while (await timer.WaitForNextTickAsync(token))
                await InvokeAsync(async () =>
                {
                    if (_busy || token.IsCancellationRequested) return;
                    await LoadAsync();
                    if (!token.IsCancellationRequested) StateHasChanged();
                });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    internal static HttpRequestMessage Request(HttpMethod method, string url, string? subject)
    {
        var message = new HttpRequestMessage(method, url);
        if (Guid.TryParse(subject, out var sub))
            message.Headers.Add(ProfileNameRules.SubjectHeader, sub.ToString("D"));
        return message;
    }

    private async Task LoadAsync()
    {
        if (_lifetime.IsCancellationRequested || !Auth.IsAuthenticated) return;
        _request?.Cancel();
        using var read = new CancellationTokenSource();
        _request = read;
        _busy = true;
        try
        {
            using var request = Request(HttpMethod.Get, Api, _account.Subject);
            using var response = await Http.SendAsync(request, read.Token);
            response.EnsureSuccessStatusCode();
            var data = await response.Content.ReadFromJsonAsync<DeploymentOverview>(read.Token) ?? throw new JsonException();
            if (read.IsCancellationRequested) return;
            _overview = data;
            _failed = false;
            _revision++;
            _rows = data.Projects.Select(Row.From).ToArray();
            _holds = data.Projects.Select(p => p.HoldName).OfType<string>().Distinct().Order().ToArray();
            _choices = data.Projects.Where(p => p.ProjectId != null).OrderBy(p => p.HoldName).ThenBy(p => p.Title).ToArray();
            ApplyFilters();
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException or NotSupportedException)
        {
            if (!read.IsCancellationRequested) _failed = true;
        }
        finally
        {
            if (_request == read)
            {
                _request = null;
                _busy = false;
            }
        }
    }

    private async Task SavedAsync(string message)
    {
        _feedback = message;
        await LoadAsync();
    }

    private void Change(string key, string? value)
    {
        Nav.NavigateTo(Nav.GetUriWithQueryParameter(key, string.IsNullOrEmpty(value) ? null : value), replace: true);
    }

    private void ApplyFilters()
    {
        var terms = Normalize(Query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        _visible = _rows.Where(r =>
            (string.IsNullOrEmpty(Hold) || r.Project.HoldName == Hold) &&
            (Filter switch
            {
                "uden-gruppe" => r.Project.ProjectId == null,
                "fejl" => r.Services.Any(s => s.Latest?.Status == "error"),
                "offline" => r.Addresses.Any(a => a.State == "offline"),
                "mangler" => _overview?.DokployComplete == true && !r.Services.Any(s => s.Latest != null),
                "arkiv" => r.Project.Archived,
                _ => true
            }) && terms.All(term => r.Text.Contains(term, StringComparison.Ordinal))).ToArray();
    }

    private void Toggle(string key)
    {
        if (!_open.Remove(key)) _open.Add(key);
    }

    private async Task ToggleScreenAsync()
    {
        try { _screenError = !await JS.InvokeAsync<bool>("lupLive.fullscreen", _screen); }
        catch (JSException) { _screenError = true; }
    }

    private void ShowService(string key)
    {
        var row = _rows.FirstOrDefault(r => r.Services.Any(s => s.Key == key));
        if (row == null) return;
        _open.Add(row.Key);
        _focusService = key;
        // The dashboard covers all teams. Preserve a matching filter, otherwise allow Back to restore it.
        if (!_visible.Contains(row)) Nav.NavigateTo("/projects/deployments");
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_focusService is not { } key || !_targets.TryGetValue(key, out var service)
            || !_visible.Any(row => row.Services.Any(s => s.Key == key))) return;
        _focusService = null;
        await service.FocusAsync();
    }

    private static string Normalize(string value) => value.ToLowerInvariant()
        .Replace("æ", "ae").Replace("ø", "oe").Replace("å", "aa");

    private sealed record Row(string Key, DeploymentProject Project, DeploymentService[] Services,
        DeploymentAddress[] Addresses, string Text)
    {

        public static Row From(DeploymentProject project)
        {
            var repos = project.Repositories;
            var services = repos.SelectMany(r => r.Services).ToArray();
            var addresses = services.SelectMany(s => s.Addresses).Concat(repos.SelectMany(r => r.Addresses))
                .Concat(project.Addresses).DistinctBy(a => a.Url).ToArray();
            var text = Normalize(string.Join(' ', new[] { project.Title, project.GroupName, project.HoldName }
                .Concat(repos.Select(r => r.FullName))
                .Concat(services.Select(s => $"{s.Name} {s.Environment} {s.Branch}"))
                .Concat(addresses.Select(a => a.Url))));
            return new(project.ProjectId?.ToString("D") ?? "repo:" + (repos.FirstOrDefault()?.FullName ?? project.Title),
                project, services, addresses, text);
        }
    }

    internal static string Stamp(DateTimeOffset? at) => at?.ToLocalTime().ToString("dd. MMM HH:mm", Danish) ?? "–";
    internal static string Duration(DeploymentEvent item)
    {
        var start = item.StartedAt;
        if (start == null || item.FinishedAt is not { } end || end < start.Value) return "–";
        var elapsed = end - start.Value;
        return elapsed.TotalMinutes >= 1 ? $"{(int)elapsed.TotalMinutes} min. {elapsed.Seconds} sek."
            : elapsed.TotalSeconds < 1 ? "Under 1 sek." : $"{elapsed.Seconds} sek.";
    }

    internal static string Status(string? status, bool complete = true) => status switch
    {
        "done" => "Gennemført", "error" => "Fejlet", "running" => "I gang", "queued" => "I kø",
        "cancelled" => "Annulleret", null when complete => "Ingen deployment", _ => "Status ukendt"
    };

    internal static string Tone(string? status) => status switch
    {
        "done" or "online" => "good", "error" or "offline" => "bad",
        "running" or "queued" or "pending" => "waiting", _ => "neutral"
    };

    private static string Availability(string state) => state switch
    {
        "online" => "Online", "offline" => "Offline", "pending" => "Afventer måling",
        "paused" => "På pause", "ambiguous" => "Flere mulige tjek",
        "error" => "Overvågning fejlede", _ => "Status ukendt"
    };

    private static string? Response(DeploymentAddress address) => address.ResponseMs is { } ms
        ? $"{ms.ToString("N0", Danish)} ms" : null;

    public void Dispose()
    {
        Auth.AuthStateChanged -= AccountChanged;
        ViewAs.Changed -= AccountChanged;
        _request?.Cancel();
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
