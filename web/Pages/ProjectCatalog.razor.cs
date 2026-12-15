using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.Public;
using Microsoft.AspNetCore.Components;

namespace Mercantec.Tech.Web.Pages;

public partial class ProjectCatalog : IDisposable
{
    private const int PageSize = 12;
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private static readonly StringComparer Alphabet = StringComparer.Create(Danish, ignoreCase: true);
    private static readonly ProjectCatalogItem[] Examples = PublicCatalog.Projects
        .Select(p => new ProjectCatalogItem("demo", p.Name, p.Description, null, p.Category, null,
            p.Path, null, true, null, CoverUrl: "/lup/assets/" + p.Cover)).ToArray();

    [Inject] private HttpClient Http { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;
    [Inject] private AuthService Auth { get; set; } = default!;
    [Inject] private ViewAsStudentContext ViewAs { get; set; } = default!;

    [SupplyParameterFromQuery(Name = "q")] public string? Query { get; set; }
    [SupplyParameterFromQuery(Name = "type")] public string? Kind { get; set; }
    [SupplyParameterFromQuery(Name = "fag")] public string? Subject { get; set; }
    [SupplyParameterFromQuery(Name = "hold")] public string? Hold { get; set; }
    [SupplyParameterFromQuery(Name = "vis")] public string? Scope { get; set; }
    [SupplyParameterFromQuery(Name = "sort")] public string? Sort { get; set; }
    [SupplyParameterFromQuery(Name = "side")] public string? PageNumber { get; set; }

    private (bool Ready, bool SignedIn, string? Subject, bool Preview) Account =>
        (Auth.IsInitialized, Auth.IsAuthenticated, Auth.Subject, ViewAs.IsActive);
    private bool Personal => Auth.IsAuthenticated && !ViewAs.IsActive;
    private bool HasFilters => !string.IsNullOrWhiteSpace(Query) || _kind != "" ||
        _subject != "" || _hold != "" || _scope != "" || _sort != "new";
    private (bool Ready, bool SignedIn, string? Subject, bool Preview) _account;
    private CancellationTokenSource? _request;
    private bool _loading = true, _failed, _disposed, _focusResults;
    private ElementReference _resultHeading;
    private ProjectCatalogItem[] _items = [], _visible = [];
    private string[] _subjects = [], _holds = [];
    private string _kind = "", _subject = "", _hold = "", _scope = "", _sort = "new";
    private int _page = 1, _pages = 1, _total;

    protected override void OnInitialized()
    {
        Auth.AuthStateChanged += AccountChanged;
        ViewAs.Changed += AccountChanged;
    }

    protected override Task OnParametersSetAsync()
    {
        if (_account != Account) return LoadAsync();
        if (!_loading) Filter();
        return Task.CompletedTask;
    }

    private void AccountChanged() => _ = InvokeAsync(async () =>
    {
        if (_disposed || _account == Account) return;
        var pending = LoadAsync();
        StateHasChanged();
        await pending;
        if (!_disposed) StateHasChanged();
    });

    private async Task LoadAsync()
    {
        _request?.Cancel();
        var account = _account = Account;
        _loading = true;
        _failed = false;
        _items = _visible = [];
        _subjects = _holds = [];
        if (!account.Ready) return;

        using var request = new CancellationTokenSource();
        _request = request;
        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Get,
                Personal ? "projects/catalog" : "projects/catalog?publicOnly=true");
            if (Personal && Guid.TryParse(account.Subject, out var sub))
                message.Headers.Add(ProfileNameRules.SubjectHeader, sub.ToString("D"));
            using var response = await Http.SendAsync(message, request.Token);
            response.EnsureSuccessStatusCode();
            var items = await response.Content.ReadFromJsonAsync<ProjectCatalogItem[]>(request.Token)
                ?? throw new JsonException();
            if (request.IsCancellationRequested || account != Account) return;
            _items = [.. items, .. Examples];
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { return; }
        catch (Exception error) when (error is JsonException or HttpRequestException or OperationCanceledException or NotSupportedException)
        {
            if (request.IsCancellationRequested || account != Account) return;
            _failed = true;
            _items = Examples;
        }
        finally
        {
            if (_request == request) _request = null;
        }
        _subjects = Options(_items.Select(x => x.Subject));
        _holds = Options(_items.Select(x => x.HoldName));
        _loading = false;
        Filter();
    }

    private static string[] Options(IEnumerable<string?> values) => values.OfType<string>()
        .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(Alphabet).Order(Alphabet).ToArray();

    private void Filter()
    {
        _kind = Kind is "group" or "demo" || (Personal && Kind is "game" or "design") ? Kind : "";
        _scope = Scope == "public" || (Personal && Scope is "mine" or "video" or "github") ? Scope : "";
        _sort = Sort is "az" or "za" or "old" ? Sort : "new";
        _subject = _subjects.FirstOrDefault(x => Alphabet.Equals(x, Subject)) ?? "";
        _hold = _holds.FirstOrDefault(x => Alphabet.Equals(x, Hold)) ?? "";
        var terms = Normalize(Query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var matches = _items.Where(item =>
            (_kind == "" || _kind == item.Kind) &&
            (_subject == "" || Alphabet.Equals(_subject, item.Subject)) &&
            (_hold == "" || Alphabet.Equals(_hold, item.HoldName)) &&
            (_scope switch
            {
                "public" => item.IsPublic && item.RepositoryUrl != null,
                "mine" => item.Path != null && item.Kind != "demo",
                "github" => item.RepositoryUrl != null,
                "video" => item.HasVideo,
                _ => true
            }) && Matches(item, terms));
        var results = (_sort switch
        {
            "az" => matches.OrderBy(x => x.Title, Alphabet),
            "za" => matches.OrderByDescending(x => x.Title, Alphabet),
            "old" => matches.OrderBy(x => x.CreatedAtUtc ?? DateTimeOffset.MaxValue).ThenBy(x => x.Title, Alphabet),
            _ => matches.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Title, Alphabet)
        }).ThenBy(x => x.Path ?? x.RepositoryUrl, StringComparer.Ordinal).ToArray();
        _total = results.Length;
        _pages = Math.Max(1, (_total + PageSize - 1) / PageSize);
        _page = int.TryParse(PageNumber, out var number) ? Math.Clamp(number, 1, _pages) : 1;
        _visible = results.Skip((_page - 1) * PageSize).Take(PageSize).ToArray();
    }

    private static string Normalize(string value) => value.ToLowerInvariant()
        .Replace("æ", "ae").Replace("ø", "oe").Replace("å", "aa");

    private static bool Matches(ProjectCatalogItem item, string[] terms)
    {
        if (terms.Length == 0) return true;
        var tech = item.Kind == "demo" && PublicCatalog.Projects.FirstOrDefault(x => x.Path == item.Path) is { } demo
            ? string.Join(" ", demo.Technologies) : "";
        var text = Normalize($"{item.Title} {item.GroupName} {item.Subject} {item.HoldName} {item.Description} {item.RepositoryUrl} {KindName(item)} {tech}");
        return terms.All(term => text.Contains(term, StringComparison.Ordinal));
    }

    private static string KindName(ProjectCatalogItem item) => item.Kind switch
    {
        "game" => "Spil", "design" => "Forløbsprojekt", "demo" => "DEMO", _ => "Gruppeprojekt"
    };

    private void Change(string key, ChangeEventArgs args) => Navigate(key, args.Value as string);
    private void Navigate(string key, string? value)
    {
        var parameters = new Dictionary<string, object?>
        {
            ["q"] = Query, ["type"] = _kind, ["fag"] = _subject, ["hold"] = _hold,
            ["vis"] = _scope, ["sort"] = _sort, ["side"] = null, [key] = value
        };
        foreach (var (name, entry) in parameters)
            if (entry is "" || name == "sort" && entry is "new" || name == "side" && entry is "1")
                parameters[name] = null;
        _focusResults = key == "side";
        Nav.NavigateTo(Nav.GetUriWithQueryParameters(parameters), replace: key != "side");
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_focusResults || _loading) return;
        _focusResults = false;
        await _resultHeading.FocusAsync();
    }

    private void Clear() => Nav.NavigateTo("/projects", replace: true);

    public void Dispose()
    {
        _disposed = true;
        Auth.AuthStateChanged -= AccountChanged;
        ViewAs.Changed -= AccountChanged;
        _request?.Cancel();
    }
}
