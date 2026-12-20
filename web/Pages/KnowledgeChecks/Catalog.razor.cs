using System.Globalization;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.Characters;
using Mercantec.Tech.Web.KnowledgeChecks;
using Microsoft.AspNetCore.Components;

namespace Mercantec.Tech.Web.Pages.KnowledgeChecks;

public partial class Catalog
{
    [Inject] private KnowledgeCheckClient Client { get; set; } = default!;
    [Inject] private AuthRedirect Redirect { get; set; } = default!;
    [Inject] private ViewAsStudentContext ViewAs { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;
    [Inject] private AuthService Auth { get; set; } = default!;

    [SupplyParameterFromQuery(Name = "vis")] public string? RequestedView { get; set; }
    [SupplyParameterFromQuery(Name = "q")] public string? RequestedSearch { get; set; }
    [SupplyParameterFromQuery(Name = "emne")] public string? RequestedTopic { get; set; }
    [SupplyParameterFromQuery(Name = "niveau")] public string? RequestedDifficulty { get; set; }
    [SupplyParameterFromQuery(Name = "karakter")] public string? RequestedCharacter { get; set; }
    [SupplyParameterFromQuery(Name = "status")] public string? RequestedStatus { get; set; }
    [SupplyParameterFromQuery(Name = "tid")] public string? RequestedTime { get; set; }
    [SupplyParameterFromQuery(Name = "sorter")] public string? RequestedSort { get; set; }

    private const int SearchLimit = 160;
    private static readonly CultureInfo DanishCulture = CultureInfo.GetCultureInfo("da-DK");
    private static readonly StringComparer Danish = StringComparer.Create(DanishCulture, ignoreCase: true);
    private static readonly (string Key, string Label)[] Tabs =
        [("oev", "Frie øvelser"), ("tildelinger", "Mine tildelinger"), ("historik", "Min historik"), ("administrer", "Administrér")];
    private static readonly string[] DefaultTopics = ["GF2", "Backend", "Frontend", "Flutter"];
    private static readonly string[] Difficulties = ["Begynder", "Mellem", "Avanceret"];

    private readonly Dictionary<Guid, Guid> _startRequests = [];
    private readonly Dictionary<Guid, string> _startErrors = [];
    private Dictionary<Guid, KnowledgeCheckHistory> _lastGraded = [];
    private Dictionary<Guid, int> _best = [];
    private string _managementSearch = "";
    private string _managementView = "";
    private string _historySearch = "";
    private string _historyView = "";
    private bool _showAllTopics;
    private bool? _filtersExpanded;
    private bool _picking;
    private string? _pickError;
    private int _generation;
    private (string? Account, bool Preview) _scope;
    private KnowledgeCheckIndex? _index;
    private string? _error;
    private string? _pilotError;
    private string? _importError;
    private string? _importStatus;
    private ElementReference _searchInput;
    private Guid? _startingPublication;
    private bool _creatingPilot;
    private bool _importingLegacy;
    private bool _focusSearch;
    private bool _disposed;

    private bool CanManage => !ViewAs.IsActive && Redirect.CurrentAppRole() == AppRole.Underviser;
    private string View => RequestedView switch
    {
        "administrer" when CanManage => "administrer",
        "historik" or "tildelinger" or "traening" => RequestedView,
        _ => "oev"
    };
    private string Search => RequestedSearch is { Length: > SearchLimit } text ? text[..SearchLimit] : RequestedSearch ?? "";
    private string Topic => RequestedTopic ?? "";
    private string Difficulty => Difficulties.FirstOrDefault(item => Danish.Equals(item, RequestedDifficulty)) ?? "";
    private string Character => CharacterCatalog.Find(RequestedCharacter)?.Slug ?? "";
    private string Status => RequestedStatus is "ny" or "igang" or "oev" or "fuld" ? RequestedStatus : "";
    private int? Minutes => RequestedTime switch { "10" => 10, "15" => 15, "5" => 5, _ => null };
    private string Sort => RequestedSort is "tid" or "titel" or "nyeste" or "score" ? RequestedSort : "";
    private int DetailCount => new[] { Difficulty, Character, Sort, Minutes?.ToString() }.Count(value => !string.IsNullOrEmpty(value));
    private bool FiltersOpen => _filtersExpanded ?? DetailCount > 0;
    private bool HasFilters => Search.Length > 0 || Topic.Length > 0 || Difficulty.Length > 0 || Character.Length > 0
        || Status.Length > 0 || Minutes.HasValue || Sort.Length > 0;

    private IEnumerable<KnowledgeCheckPublicationView> Assignments =>
        _index?.Publications.Where(item => item.IsActive && item.HoldId is not null && !item.CanManage) ?? [];
    private int AssignmentCount => Assignments.Count();
    private IEnumerable<KnowledgeCheckPublicationView> Practice =>
        _index?.Publications.Where(item => item.IsActive && item.HoldId is null && item.IsCurrentPractice) ?? [];
    private IEnumerable<KnowledgeCheckPublicationView> Managed =>
        _index?.Publications.Where(item => item.CanManage) ?? [];
    private IEnumerable<string> Topics => DefaultTopics.Concat(Practice.SelectMany(TopicsOf).Order(Danish)).Distinct(Danish);
    private IEnumerable<CharacterProfile> Hosts
    {
        get
        {
            var slugs = Practice.Select(item => item.CharacterHost?.Slug).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            var selected = Character;
            return CharacterCatalog.All.Where(character => slugs.Contains(character.Slug) || character.Slug == selected)
                .OrderBy(character => character.Name, Danish);
        }
    }

    private IEnumerable<KnowledgeCheckPublicationView> MatchingPractice
    {
        get
        {
            var topic = Topic;
            var difficulty = Difficulty;
            var character = Character;
            var search = Search.Trim();
            return Practice.Where(item =>
                (topic.Length == 0 || TopicsOf(item).Contains(topic, Danish))
                && (difficulty.Length == 0 || Danish.Equals(difficulty, DifficultyOf(item)))
                && (character.Length == 0 || string.Equals(character, item.CharacterHost?.Slug, StringComparison.OrdinalIgnoreCase))
                && (Minutes is not int limit || item.EstimatedMinutes <= limit)
                && (search.Length == 0 || MatchesSearch(item, search)));
        }
    }

    private string ProgressOf(KnowledgeCheckPublicationView item) =>
        item.ActiveAttemptId.HasValue ? "igang" :
        !_lastGraded.TryGetValue(item.Id, out var latest) ? "ny" :
        latest.Score == latest.QuestionCount ? "fuld" : "oev";

    private IEnumerable<KnowledgeCheckPublicationView> Sorted(IEnumerable<KnowledgeCheckPublicationView> items)
    {
        var sorted = Sort switch
        {
            "tid" => items.OrderBy(item => item.EstimatedMinutes ?? int.MaxValue),
            "titel" => items.OrderBy(item => item.Title, Danish),
            "nyeste" => items.OrderByDescending(item => item.CreatedAtUtc),
            "score" => items.OrderBy(item => _lastGraded.TryGetValue(item.Id, out var latest) && latest.QuestionCount > 0
                ? (double)latest.Score!.Value / latest.QuestionCount : double.MaxValue),
            _ => items.OrderBy(item => ProgressOf(item) switch { "igang" => 0, "oev" => 1, "ny" => 2, _ => 3 })
                .ThenByDescending(item => item.CharacterHost is not null)
        };
        return sorted.ThenBy(item => item.Title, Danish).ThenBy(item => item.Id);
    }

    private Guid[] RehearsalAttempts => MatchingPractice
        .Where(item => Status is "" or "oev" && ProgressOf(item) == "oev")
        .Select(item => _lastGraded.GetValueOrDefault(item.Id))
        .OfType<KnowledgeCheckHistory>().Where(a => a.CanOpen && a.Score < a.QuestionCount)
        .OrderByDescending(a => a.SubmittedAtUtc).Take(10).Select(a => a.AttemptId).ToArray();

    private static bool ContainsText(string text, string query) =>
        DanishCulture.CompareInfo.IndexOf(text, query.Trim(), CompareOptions.IgnoreCase) >= 0;

    private IEnumerable<KnowledgeCheckHistory> History => _index!.History
        .Where(a => ContainsText(a.Title, _historySearch) && (_historyView switch
        {
            "igang" => a.Status == "started",
            "fejl" => a.Score < a.QuestionCount,
            "fuld" => a.Score == a.QuestionCount,
            "venter" => a.Status != "started" && a.Score is null,
            _ => true
        }));

    private static string[] TopicsOf(KnowledgeCheckPublicationView item) =>
        item.LegacyDiscovery?.Categories is { Length: > 0 } categories ? categories
        : string.IsNullOrWhiteSpace(item.Topic) ? [] : [item.Topic];

    private static string? DifficultyOf(KnowledgeCheckPublicationView item) =>
        item.CharacterHost?.Difficulty ?? item.LegacyDiscovery?.Difficulty;

    private static CharacterProfile? HostOf(KnowledgeCheckPublicationView item) =>
        CharacterCatalog.Find(item.CharacterHost?.Slug);

    private static bool MatchesSearch(KnowledgeCheckPublicationView item, string search)
    {
        var corpus = $"{item.Title} {item.Description} {string.Join(" ", TopicsOf(item))} {HostOf(item)?.Name}";
        return DanishCulture.CompareInfo.IndexOf(corpus, search, CompareOptions.IgnoreCase) >= 0;
    }

    private string ViewUrl(string view) => CatalogUrl(view, Search, Topic, Difficulty, Character);
    private string TopicUrl(string topic) => CatalogUrl("oev", Search, topic, Difficulty, Character);
    private string ProgressUrl(string status) =>
        Nav.GetUriWithQueryParameters(ViewUrl("oev"), new Dictionary<string, object?> { ["status"] = NullIfEmpty(status) });

    private string CatalogUrl(string view, string search, string topic, string difficulty, string character) =>
        FilterableUrl("/videnstjek", view, null, search, topic, difficulty, character);

    private string AttemptUrl(Guid publicationId, Guid? attemptId = null) =>
        FilterableUrl($"/videnstjek/{publicationId}", View == "oev" ? null : View, attemptId, Search, Topic, Difficulty, Character);

    private string FilterableUrl(string path, string? view, Guid? attempt, string search, string topic, string difficulty, string character) =>
        Nav.GetUriWithQueryParameters(Nav.ToAbsoluteUri(path).AbsoluteUri, new Dictionary<string, object?>
        {
            ["vis"] = view,
            ["forsog"] = attempt?.ToString(),
            ["q"] = NullIfEmpty(search),
            ["emne"] = NullIfEmpty(topic),
            ["niveau"] = NullIfEmpty(difficulty),
            ["karakter"] = NullIfEmpty(character),
            ["status"] = NullIfEmpty(Status),
            ["tid"] = Minutes,
            ["sorter"] = NullIfEmpty(Sort)
        });

    private static string? NullIfEmpty(string value) => value.Length > 0 ? value : null;

    private void ChangeSearch(ChangeEventArgs change) =>
        Nav.NavigateTo(CatalogUrl("oev", change.Value as string ?? "", Topic, Difficulty, Character), replace: true);

    private void ChangeDifficulty(ChangeEventArgs change) =>
        Nav.NavigateTo(CatalogUrl("oev", Search, Topic, change.Value as string ?? "", Character));

    private void ChangeCharacter(ChangeEventArgs change) =>
        Nav.NavigateTo(CatalogUrl("oev", Search, Topic, Difficulty, change.Value as string ?? ""));

    private void ChangeFilter(string name, ChangeEventArgs change) =>
        Nav.NavigateTo(Nav.GetUriWithQueryParameters(ViewUrl("oev"), new Dictionary<string, object?>
            { [name] = NullIfEmpty(change.Value as string ?? "") }));

    private void ClearFilters()
    {
        _focusSearch = true;
        _showAllTopics = false;
        _filtersExpanded = null;
        _pickError = null;
        Nav.NavigateTo("/videnstjek?vis=oev");
    }

    protected override Task OnInitializedAsync()
    {
        _scope = (Auth.Subject, ViewAs.IsActive);
        Auth.AuthStateChanged += AccountChanged;
        ViewAs.Changed += AccountChanged;
        return LoadAsync();
    }

    private void AccountChanged() => _ = InvokeAsync(async () =>
    {
        if (_disposed || _scope == (Auth.Subject, ViewAs.IsActive)) return;
        _scope = (Auth.Subject, ViewAs.IsActive);
        _managementSearch = _historySearch = _managementView = _historyView = "";
        _importError = _importStatus = _pilotError = _pickError = null;
        _index = null;
        _startRequests.Clear();
        _startErrors.Clear();
        _lastGraded.Clear();
        _best.Clear();
        StateHasChanged();
        await LoadAsync();
        if (!_disposed) StateHasChanged();
    });

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_focusSearch || HasFilters || View != "oev" || ViewAs.IsActive) return;
        _focusSearch = false;
        await _searchInput.FocusAsync();
    }

    private async Task LoadAsync()
    {
        var generation = ++_generation;
        if (ViewAs.IsActive) return;
        _error = null;
        try
        {
            var index = await Client.GetAsync<KnowledgeCheckIndex>();
            if (generation != _generation || _disposed) return;
            _index = index;
            var graded = index.History.Where(a => a.Status == "graded" && a.Score.HasValue).GroupBy(a => a.PublicationId);
            _lastGraded = graded.ToDictionary(g => g.Key, g => g.MaxBy(a => a.SubmittedAtUtc)!);
            _best = graded.ToDictionary(g => g.Key, g => g.Max(a => a.Score!.Value));
        }
        catch (KnowledgeCheckException ex) { if (generation == _generation) _error = ex.Message; }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            if (generation == _generation) _error = "Videnstjek kunne ikke hentes. Prøv igen.";
        }
    }

    private async Task PickAsync(KnowledgeCheckPublicationView[] items)
    {
        if (items.Length == 0 || _startingPublication is not null) return;
        _pickError = null;
        var fresh = items.Where(item => item.LatestAttemptId is null).ToArray();
        var pool = fresh.Length > 0 ? fresh : items;
        var quiz = pool[Random.Shared.Next(pool.Length)];
        if (quiz.ActiveAttemptId is Guid active)
            Nav.NavigateTo(AttemptUrl(quiz.Id, active));
        else
        {
            _picking = true;
            try
            {
                await StartPracticeAsync(quiz);
                _pickError = _startErrors.GetValueOrDefault(quiz.Id);
            }
            finally { _picking = false; }
        }
    }

    private async Task StartPracticeAsync(KnowledgeCheckPublicationView publication)
    {
        if (_disposed || ViewAs.IsActive || publication.HoldId is not null || _startingPublication is not null) return;

        _startingPublication = publication.Id;
        var generation = _generation;
        _startErrors.Remove(publication.Id);
        if (!_startRequests.TryGetValue(publication.Id, out var requestId))
        {
            requestId = Guid.NewGuid();
            _startRequests.Add(publication.Id, requestId);
        }

        try
        {
            var attempt = await Client.SendAsync<KnowledgeCheckAttemptView>(HttpMethod.Post,
                $"publications/{publication.Id}/attempts", new KnowledgeCheckStart(requestId));
            if (generation != _generation) return;
            _startRequests.Remove(publication.Id);
            if (_disposed || ViewAs.IsActive) return;

            if (_index is { } index)
            {
                var cardIndex = Array.FindIndex(index.Publications, item => item.Id == publication.Id);
                if (cardIndex >= 0)
                {
                    index.Publications[cardIndex] = index.Publications[cardIndex] with
                    {
                        ActiveAttemptId = attempt.Status == "started" ? attempt.Id : null,
                        LatestAttemptId = attempt.Id
                    };
                }
            }

            if (View == "oev")
                Nav.NavigateTo(AttemptUrl(publication.Id, attempt.Id));
        }
        catch (KnowledgeCheckException ex) { _startErrors[publication.Id] = ex.Message; }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            _startErrors[publication.Id] = "Quizzen kunne ikke åbnes. Prøv igen.";
        }
        finally { _startingPublication = null; }
    }

    private async Task CreatePilotAsync()
    {
        if (_creatingPilot) return;
        _pilotError = null;
        _creatingPilot = true;
        try
        {
            var draft = await Client.SendAsync<KnowledgeCheckDraftView>(HttpMethod.Post, "pilot");
            Nav.NavigateTo($"/videnstjek/rediger/{draft.Id}");
        }
        catch (KnowledgeCheckException ex) { _pilotError = ex.Message; }
        catch (HttpRequestException) { _pilotError = "Eksemplet kunne ikke oprettes. Prøv igen."; }
        finally { _creatingPilot = false; }
    }

    private async Task ImportLegacyAsync()
    {
        if (_importingLegacy) return;
        _importingLegacy = true;
        _importError = null;
        _importStatus = null;
        try
        {
            var result = await Client.SendAsync<KnowledgeCheckLegacyImport>(HttpMethod.Post, "legacy-import");
            _importStatus = result.Added == 0
                ? "Du har allerede importeret alle videnstjek fra det gamle katalog."
                : $"{result.Added} videnstjek er tilføjet som kladder."
                    + (result.Existing > 0 ? $" {result.Existing} var allerede importeret." : "");
            await LoadAsync();
        }
        catch (KnowledgeCheckException ex) { _importError = ex.Message; }
        catch (HttpRequestException) { _importError = "Importen kunne ikke gennemføres. Prøv igen."; }
        finally { _importingLegacy = false; }
    }

    private static string QuestionLabel(int count) => $"{count} spørgsmål";
    private static string QuizCountLabel(int count) => count == 1 ? "1 quiz" : $"{count} quizzer";

    private static string StatusLabel(string status) => status switch
    {
        "started" => "I gang",
        "submitted" => "Afleveret",
        "graded" => "Vurderet",
        _ => "Forsøg"
    };

    private static string AssignmentAction(KnowledgeCheckPublicationView item) => item.ActiveAttemptId is not null
        ? "Fortsæt"
        : item.LatestAttemptId is not null ? "Åbn videnstjek" : "Start";

    private static string FormatDate(DateTime date) => date.ToLocalTime().ToString("d. MMM yyyy", DanishCulture);

    public void Dispose()
    {
        _disposed = true;
        Auth.AuthStateChanged -= AccountChanged;
        ViewAs.Changed -= AccountChanged;
    }
}
