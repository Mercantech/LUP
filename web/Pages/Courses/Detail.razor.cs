using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.Navigation;
using Mercantec.Tech.Web.Notion;
using Microsoft.AspNetCore.Components;

namespace Mercantec.Tech.Web.Pages.Courses;

public partial class Detail
{
    [Inject] private AuthService Auth { get; set; } = null!;
    [Inject] private ViewAsStudentContext ViewAs { get; set; } = null!;
    [Inject] private HttpClient Http { get; set; } = null!;
    [Inject] private NavigationManager Nav { get; set; } = null!;
    [Inject] private NotionClient Pages { get; set; } = null!;
    [Parameter] public Guid Id { get; set; }
    [SupplyParameterFromQuery(Name = "view")] public string? View { get; set; }
    [SupplyParameterFromQuery(Name = "create")] public bool Create { get; set; }
    [SupplyParameterFromQuery(Name = "quest")] public Guid? RequestedQuestId { get; set; }
    [SupplyParameterFromQuery(Name = "status")] public string? SubmissionFilter { get; set; }
    [SupplyParameterFromQuery(Name = "event")] public Guid? RequestedEventId { get; set; }
    [SupplyParameterFromQuery(Name = "material")] public Guid? RequestedMaterialId { get; set; }
    [SupplyParameterFromQuery(Name = "group")] public Guid? RequestedGroupId { get; set; }
    private HoldWorkspaceView? _workspace;
    private string? _lectioSite;
    private CancellationTokenSource _requests = new();
    private string? _identity, _error, _notice;
    private Guid _loadedId;
    private bool _loading = true, _disposed, _adding;
    private bool _editingTemplate, _savingTemplate;
    private string? _editTemplateSlug, _templateError;
    private string _memberName = "", _memberSub = "", _memberLectio = "";
    private string _studentQuery = "";
    private ElectiveLectioStudent[] _students = [];
    private ElectiveLectioStudent? _selectedStudent;
    private CancellationTokenSource? _studentSearch;
    private bool _studentSearching;
    private string? _studentSearchError;
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private static readonly TimeZoneInfo Copenhagen = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");
    private bool CanManage => _workspace?.CanManage == true && !ViewAs.IsActive;
    private void PreviewCourse()
    {
        if (CanManage) ViewAs.EnterCourse(new Uri(Nav.Uri).PathAndQuery);
    }

    private string ActiveView => WorkspaceNavigation.NormalizeView(View) switch
    {
        "submissions" when !CanManage => "quests",
        "settings" when !CanManage => "groups",
        "github" when ViewAs.IsActive => "quests",
        var view => view
    };
    private string ActiveSection => WorkspaceNavigation.PrimarySection(ActiveView);
    private string[] LearningObjectives => (_workspace?.Courses ?? [])
        .Select(c => c.LearningObjectives?.Trim()).OfType<string>().Where(goal => goal.Length > 0).Distinct().ToArray();
    private bool _creatingPage, _savingPage;
    private string _pageTitle = "";

    private void CancelNewPage()
    {
        _creatingPage = false;
        _pageTitle = "";
    }

    private async Task CreatePage()
    {
        if (!CanManage || _workspace is null || _savingPage || string.IsNullOrWhiteSpace(_pageTitle)) return;
        var ct = _requests.Token;
        _savingPage = true;
        _error = null;
        try
        {
            var page = await Pages.Create(_workspace.HoldId, _pageTitle.Trim(), null, ct, atRoot: true);
            if (!ct.IsCancellationRequested)
            {
                CancelNewPage();
                Nav.NavigateTo(PageHref(page.Id));
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) when (ex is NotionException or HttpRequestException or OperationCanceledException)
        {
            if (!ct.IsCancellationRequested) _error = "Siden kunne ikke oprettes. Prøv igen.";
        }
        finally { _savingPage = false; }
    }

    private void ToggleHoldTemplate()
    {
        if (!CanManage || _savingTemplate) return;
        _editingTemplate = !_editingTemplate;
        _editTemplateSlug = _workspace?.TemplateSlug;
        _templateError = null;
        _notice = null;
    }

    private async Task SaveHoldTemplate()
    {
        if (!CanManage || _workspace is null || !_editingTemplate || _savingTemplate
            || _editTemplateSlug is null && _workspace.TemplateSlug is null) return;

        var ct = _requests.Token;
        _savingTemplate = true;
        _templateError = null;
        try
        {
            using var response = await Http.PutAsJsonAsync($"holds/{_workspace.HoldId:D}/template",
                new UpdateHoldTemplate(_editTemplateSlug), ct);
            ct.ThrowIfCancellationRequested();
            if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
            {
                _templateError = "Fag og målpinde kunne ikke hentes. Prøv igen om lidt.";
                return;
            }

            response.EnsureSuccessStatusCode();
            var update = await response.Content.ReadFromJsonAsync<HoldTemplateUpdateResult>(ct)
                ?? throw new HttpRequestException("Missing hold template update");
            ct.ThrowIfCancellationRequested();
            _editingTemplate = false;
            _notice = _editTemplateSlug is null ? "Holdtype gemt som brugerdefineret." : update.AddedGoals switch
            {
                0 => "Undervisningsplanen er gemt. Målpindene er ajour.",
                1 => "Undervisningsplanen er gemt. 1 målpind tilføjet.",
                _ => $"Undervisningsplanen er gemt. {update.AddedGoals} målpinde tilføjet."
            };
            if (update.CreatedDraft)
                _notice += " En kladde er klar i forløbseditoren.";
            await RefreshSummary();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            if (!ct.IsCancellationRequested) _templateError = "Holdtypen kunne ikke gemmes. Prøv igen.";
        }
        finally { _savingTemplate = false; }
    }

    private string EditorHref => WorkspaceNavigation.Editor(_workspace!.HoldId, Id, publishedOnly: !CanManage);
    private string AssignmentsHref => ViewHref("submissions");
    private string QuestHref(Guid questId) => WorkspaceNavigation.Quest(questId, Id, holdId: _workspace?.HoldId);
    private string PageHref(Guid pageId) => WorkspaceNavigation.Page(pageId, Id, publishedOnly: !CanManage, holdId: _workspace?.HoldId);
    private string ViewHref(string view, bool create = false) => WorkspaceNavigation.View(Id, view, create: create);
    private static DateTimeOffset LocalTime(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, Copenhagen);
    private static string LocalDate(DateTimeOffset value) => LocalTime(value).ToString("d. MMM yyyy", Danish);
    private static string PageState(WorkspacePage page) => page.PublishedAtUtc is null ? "Kladde" : page.HasUnpublishedChanges ? "Ny kladde" : "Udgivet";
    private IEnumerable<(string Key, string Label, string Icon, int? Count)> Tabs
    {
        get
        {
            yield return ("overview", "Overblik", "screen", null);
            yield return ("content", "Undervisning", "book", _workspace?.Pages.Length ?? 0);
            yield return ("quests", "Opgaver", "target", _workspace?.QuestCount);
            if (!ViewAs.IsActive) yield return ("projects", "Projekter", "screen", null);
            yield return ("calendar", "Kalender", "calendar", null);
            yield return ("quiz", "Klassequiz", "rocket", null);
            yield return ("groups", "Klassen", "people", _workspace?.GroupCount);
        }
    }
    protected override void OnInitialized() { Auth.AuthStateChanged += AccountChanged; ViewAs.Changed += AccountChanged; }
    protected override async Task OnParametersSetAsync()
    {
        if (!Auth.IsInitialized) return;
        if (_loadedId != Id || _identity != $"{Auth.Subject}:{ViewAs.IsActive}") await Reload();
    }
    private void AccountChanged() => _ = InvokeAsync(async () =>
    {
        if (_identity != $"{Auth.Subject}:{ViewAs.IsActive}") await Reload();
        StateHasChanged();
    });
    private async Task Reload()
    {
        CancelNewPage();
        _editingTemplate = false;
        _editTemplateSlug = _templateError = null;
        _workspace = null; _memberName = _memberSub = _memberLectio = ""; _notice = null;
        ClearStudentSearch();
        await RefreshSummary();
    }
    private async Task RefreshSummary()
    {
        if (_disposed || !Auth.IsInitialized) return;
        _requests.Cancel(); _requests.Dispose(); _requests = new();
        var ct = _requests.Token;
        _identity = $"{Auth.Subject}:{ViewAs.IsActive}"; _loadedId = Id;
        _loading = _workspace is null; _error = null;
        if (!Auth.IsAuthenticated) { _loading = false; return; }
        try
        {
            using var response = await Http.GetAsync($"hold-workspace/{Id}?publishedOnly={ViewAs.IsActive.ToString().ToLowerInvariant()}"
                + (ViewAs.IsCoursePreview ? "&sharedOnly=true" : ""), ct);
            if (!response.IsSuccessStatusCode) throw new HttpRequestException(response.StatusCode == System.Net.HttpStatusCode.NotFound
                ? "Holdet findes ikke, eller din konto har ikke adgang til det." : "Holdet kunne ikke hentes. Kontrollér forbindelsen, og prøv igen.");
            var result = await response.Content.ReadFromJsonAsync<HoldWorkspaceView>(ct);
            ct.ThrowIfCancellationRequested();
            _workspace = result ?? throw new HttpRequestException("Serveren returnerede et tomt overblik.");
            _lectioSite = CanManage ? LectioTeacherSite.Read(response) : null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException)
        { if (!ct.IsCancellationRequested) _error = ex is HttpRequestException ? ex.Message : "Holdets overblik kunne ikke læses. Prøv igen."; }
        finally { if (!ct.IsCancellationRequested) _loading = false; }
    }
    private void ClearStudentSearch()
    {
        _studentSearch?.Cancel();
        _studentSearch = null;
        _studentQuery = "";
        _students = [];
        _selectedStudent = null;
        _studentSearching = false;
        _studentSearchError = null;
    }

    private async Task SearchStudents()
    {
        _studentSearch?.Cancel();
        _studentSearch = null;
        _students = [];
        _studentSearchError = null;
        var query = _studentQuery.Trim();
        _studentSearching = CanManage && query.Length >= 2;
        if (!_studentSearching) return;

        using var search = CancellationTokenSource.CreateLinkedTokenSource(_requests.Token);
        _studentSearch = search;
        try
        {
            await Task.Delay(250, search.Token);
            var students = await Http.GetFromJsonAsync<ElectiveLectioStudent[]>(
                $"electives/lectio-students?q={Uri.EscapeDataString(query)}", search.Token);
            if (!search.IsCancellationRequested) _students = students ?? [];
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            if (!search.IsCancellationRequested) _studentSearchError = "Eleverne kunne ikke hentes fra Lectio. Prøv igen.";
        }
        finally
        {
            if (ReferenceEquals(_studentSearch, search))
            {
                _studentSearch = null;
                _studentSearching = false;
            }
        }
    }

    private async Task AddMember()
    {
        if (_adding || !CanManage || _workspace is null) return;
        _error = _notice = null;
        var selected = _selectedStudent;
        var lectioId = selected?.LectioId ?? _memberLectio.Trim();
        var name = selected?.DisplayName ?? _memberName.Trim();
        Guid? sub = null;
        if (selected is null && !string.IsNullOrWhiteSpace(_memberSub))
        {
            if (!Guid.TryParse(_memberSub, out var id) || id == Guid.Empty) { _error = "Kontoens Auth-id skal være en gyldig GUID."; return; }
            sub = id;
        }
        if (sub is null && lectioId.Length == 0) { _error = "Angiv et Lectio-id eller kontoens Auth-id."; return; }
        _adding = true;
        var holdId = _workspace.HoldId;
        var ct = _requests.Token;
        try
        {
            if (selected is not null)
            {
                using var resolve = await Http.PostAsJsonAsync("lectio/auth-links/resolve", new { lectioIds = new[] { lectioId } }, ct);
                resolve.EnsureSuccessStatusCode();
                var matches = await resolve.Content.ReadFromJsonAsync<LectioLinks>(ct);
                sub = matches?.Links.FirstOrDefault(link => string.Equals(lectioId, link.LectioId, StringComparison.OrdinalIgnoreCase))?.AuthSub;
            }
            ct.ThrowIfCancellationRequested();
            using var response = await Http.PostAsJsonAsync($"holds/{holdId}/memberships", new
            { userSub = sub, lectioId = lectioId.Length == 0 ? null : lectioId, displayName = name, source = "manual" }, ct);
            ct.ThrowIfCancellationRequested();
            if (!response.IsSuccessStatusCode) { _error = response.StatusCode == System.Net.HttpStatusCode.Conflict ? "Eleven findes allerede på holdet." : "Eleven kunne ikke tilføjes. Kontrollér oplysningerne, og prøv igen."; return; }
            _memberName = _memberSub = _memberLectio = "";
            ClearStudentSearch();
            await RefreshSummary(); _notice = "Eleven er tilføjet til holdet.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException)
        { if (!ct.IsCancellationRequested) _error = "Eleven kunne ikke tilføjes. Kontrollér forbindelsen, og prøv igen."; }
        finally { _adding = false; }
    }
    private sealed record LectioLinks(LectioLink[] Links);
    private sealed record LectioLink(string LectioId, Guid AuthSub);

    public void Dispose()
    {
        _disposed = true; Auth.AuthStateChanged -= AccountChanged; ViewAs.Changed -= AccountChanged;
        _requests.Cancel(); _requests.Dispose();
    }
}
