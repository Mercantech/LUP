using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Courses;
using Mercantec.Tech.Web.Learning;
using Mercantec.Tech.Web.Navigation;
using Microsoft.AspNetCore.Components;

namespace Mercantec.Tech.Web.Components;

public partial class HoldCreationGuide
{
    [Inject] private HttpClient Http { get; set; } = null!;
    [Inject] private NavigationManager Nav { get; set; } = null!;
    [Parameter] public IReadOnlyDictionary<string, Guid> Existing { get; set; } = new Dictionary<string, Guid>();
    [Parameter] public bool StartLectio { get; set; }
    [Parameter] public EventCallback OnClose { get; set; }
    private static readonly string[] Steps = ["Hold", "Plan", "Elever og grupper", "Projekter", "Quests", "Gennemse"];
    private ProjectHoldGuide D = new();
    private ProjectHoldGuide? _saved;
    private GuideOptions? _options;
    private GuidePlan? _plan;
    private ElementReference _heading;
    private bool _busy, _focus, _all;
    private string? _error, _notice;
    private string _name = "", _account = "", _search = "", _deadline = "";
    private int _size = 3;
    private readonly CancellationTokenSource _life = new();
    private CancellationToken Ct => _life.Token;
    private sealed record SourceHold(string Key, string Name);
    private sealed record Link(string LectioId, Guid AuthSub);
    private sealed record Resolved(Link[] Links);
    private sealed record Created(Guid Id);
    private ElectiveLectioStudent[] _matches = [];
    private SourceHold[] _holds = [];
    private int Unassigned => D.Pupils.Count(p => string.IsNullOrWhiteSpace(p.Group));
    private int Unlinked => D.Pupils.Count(p => p.UserSub == null);
    private int GroupCount => D.Groups().Count();
    private bool Linked => D.LinkCourse && !string.IsNullOrWhiteSpace(D.CourseTitle);
    private bool CustomVideo => D.Video || D.Standards.Any(q => q.Selected && q.Video);
    private string[] AutomaticNames => new[]
    {
        D.ProjectQuests.Description ? $"Beskrivelse på {ProjectQuestOptions.DescriptionWords} ord" : null,
        D.ProjectQuests.Readme ? $"README på {D.ProjectQuests.ReadmeWords} ord" : null,
        D.ProjectQuests.Image ? "Projektbillede" : null,
        D.ProjectQuests.Video && !CustomVideo ? "Demovideo" : null
    }.OfType<string>().ToArray();
    private bool HasPublished => D.Video && D.PublishVideo || D.Standards.Any(q => q.Selected && q.Published);
    private int GitChoices => (D.AllowEmpty ? 1 : 0) + D.TemplateNames().Length;
    private Guid? _teacherBinding;
    private bool UsingManaged => _options?.ManagedGit == true && D.BindingId == null;
    private bool GitConnected => UsingManaged || D.BindingId != null;
    private string[] ApprovedTemplates => _options?.ManagedTemplates ?? [];
    private bool HasUnapproved => UsingManaged && D.TemplateNames().Except(ApprovedTemplates, StringComparer.OrdinalIgnoreCase).Any();
    private void SelectGitDestination()
    {
        _teacherBinding = _options!.Organizations.FirstOrDefault(o => o.Id != Guid.Empty &&
            string.Equals(o.Name, ProjectGitDefaults.Organization, StringComparison.OrdinalIgnoreCase))?.Id;
        if (D.BindingId != _teacherBinding) D.BindingId = _options.ManagedGit ? null : _teacherBinding;
    }
    private void SetTemplate(string name, bool enabled)
    {
        var selected = D.TemplateNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (enabled) selected.Add(name); else selected.Remove(name);
        D.Templates = string.Join("\n", selected);
    }
    private void KeepApproved() => D.Templates = string.Join("\n", D.TemplateNames().Intersect(ApprovedTemplates, StringComparer.OrdinalIgnoreCase));
    private string RepoPreview(string group) => $"{ProjectGitDefaults.Organization}/{ProjectNames.RepositoryPrefix(D.SubjectForGit(_plan?.Subjects), group)}-…";
    private string GitInfo => GitChoices switch
    {
        0 => "Vælg mindst én mulighed for Git.",
        1 when GitConnected => "LUP opretter automatisk et offentligt repo til hver gruppe.",
        1 => "LUP opretter automatisk et offentligt repo til hver gruppe, når GitHub er forbundet.",
        _ => $"Gruppen vælger mellem {GitChoices} muligheder, før repoet bliver oprettet."
    };
    private static string Singular(string text) => text switch
    {
        "elever" => "elev", "grupper" => "gruppe", "projekter" => "projekt", "fælles notesbøger" => "fælles notesbog",
        "repos bestilt ved oprettelse" => "repo bestilt ved oprettelse", "medlemssider" => "medlemsside",
        "automatiske projektquests" => "automatisk projektquest", "andre quests" => "anden quest",
        "aktive videoregler" => "aktiv videoregel", _ => text
    };
    private (int Value, string Text)[] Counts =>
    [
        (D.Pupils.Count, "elever"), (GroupCount, "grupper"), (GroupCount, "projekter"),
        (GitConnected && GitChoices == 1 ? GroupCount : 0, "repos bestilt ved oprettelse"),
        (GroupCount, "fælles notesbøger"), (D.Pupils.Count - Unassigned, "medlemssider"),
        (AutomaticNames.Length, "automatiske projektquests"),
        (D.Standards.Count(q => q.Selected) + (D.Video ? 1 : 0), "andre quests"),
        (D.Standards.Count(q => q.Selected && q.Published && q.Video) +
            (D.Video && D.PublishVideo || D.ProjectQuests.Video && !CustomVideo ? 1 : 0), "aktive videoregler")
    ];
    protected override Task OnInitializedAsync() => Init();
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_focus) { _focus = false; await _heading.FocusAsync(); }
    }
    private async Task Run(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        _error = _notice = null;
        try { await action(); }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
        { _error = "Der kom ikke et gyldigt svar. Dine valg er bevaret. Prøv igen."; }
        finally { _busy = false; }
    }
    private Task Init() => Run(async () =>
    {
        _options = await Http.GetFromJsonAsync<GuideOptions>("forloeb/guide", Ct) ?? throw new JsonException();
        _saved = _options.Draft;
        D.Lectio = StartLectio;
        SelectGitDestination();
        if (_saved == null && StartLectio) await ReadHolds(false);
    });
    private Task Resume() => Run(async () =>
    {
        D = _saved!;
        SelectGitDestination();
        D.NormalizeGeneratedGroups();
        _saved = null;
        _deadline = D.DeadlineUtc is {} utc ? HoldTime.Input(utc) : "";
        if (D.Lectio) await ReadHolds(false);
        if (D.TemplateSlug != null) await ReadPlan(true);
    });
    private Task StartNew() => Run(async () =>
    {
        D = new() { DraftVersion = _saved!.DraftVersion, Lectio = StartLectio };
        SelectGitDestination();
        _saved = null;
        _notice = "Gemmer du en ny kladde, erstatter den den tidligere.";
        if (D.Lectio) await ReadHolds(false);
    });
    private void Teacher(Guid id, bool value) { if (value) D.Teachers.Add(id); else D.Teachers.Remove(id); }
    private List<GuidePupil> _manual = [], _fromLectio = [];
    private Task Source(bool lectio) => Run(async () =>
    {
        if (lectio != D.Lectio)
        {
            if (D.Lectio) _fromLectio = D.Pupils; else _manual = D.Pupils;
            D.Pupils = lectio ? _fromLectio : _manual;
            D.Lectio = lectio;
            AssignNewPupils();
        }
        if (lectio) await ReadHolds(_all);
    });
    private Task LoadHolds(bool all) => Run(() => ReadHolds(all));
    private static string? Text(JsonElement e, string key) => e.TryGetProperty(key, out var item) &&
        item.ValueKind == JsonValueKind.String ? item.GetString()?.Trim() : null;
    private static JsonElement[] ArrayOf(JsonElement e, string key)
    {
        if (e.ValueKind == JsonValueKind.Object && !e.TryGetProperty(key, out var values) && e.TryGetProperty("hold", out var hold)) e = hold;
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var items)) e = items;
        if (e.ValueKind != JsonValueKind.Array) throw new JsonException();
        return e.EnumerateArray().ToArray();
    }
    private async Task ReadHolds(bool all)
    {
        var data = await Http.GetFromJsonAsync<JsonElement>("lectio/holds/" + (all ? "saved" : "tracked"), Ct);
        _holds = ArrayOf(data, "holds").Select(e => new SourceHold(Text(e, "lectioHoldKey") ?? "", Text(e, "name") ?? Text(e, "lectioHoldKey") ?? ""))
            .Where(h => h.Key != "").DistinctBy(h => h.Key, StringComparer.OrdinalIgnoreCase).OrderBy(h => h.Name).ToArray();
        _all = all;
    }
    private async Task<Link[]> Resolve(string[] ids)
    {
        if (ids.Length == 0) return [];
        using var response = await Http.PostAsJsonAsync("lectio/auth-links/resolve", new { lectioIds = ids }, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Resolved>(Ct))?.Links ?? [];
    }
    private Task ChooseLectio(ChangeEventArgs args) => Run(async () =>
    {
        var key = args.Value?.ToString() ?? "";
        var previous = D.LectioKey;
        D.LectioKey = "";
        if (key == "" || Existing.ContainsKey(key)) { D.Pupils = []; return; }
        var body = await Http.GetFromJsonAsync<JsonElement>("lectio/holds/by-lectio/" + Uri.EscapeDataString(key), Ct);
        var pupils = ArrayOf(body, "members").Select(m => new GuidePupil
        {
            LectioId = Text(m,"studentLectioId") ?? Text(m,"lectioId"), Name = Text(m,"studentName") ?? Text(m,"name") ?? "Elev"
        }).ToArray();
        if (pupils.Any(p => string.IsNullOrWhiteSpace(p.LectioId))) throw new JsonException();
        var roster = pupils.DistinctBy(p => p.LectioId, StringComparer.OrdinalIgnoreCase).ToList();
        var links = await Resolve(roster.Select(p => p.LectioId!).ToArray());
        foreach (var pupil in roster)
        {
            pupil.UserSub = links.FirstOrDefault(l => l.LectioId.Equals(pupil.LectioId, StringComparison.OrdinalIgnoreCase))?.AuthSub;
            if (previous == key) pupil.Group = D.Pupils.FirstOrDefault(p => p.LectioId == pupil.LectioId)?.Group ?? "";
        }
        D.LectioKey = key;
        D.Pupils = roster;
        AssignNewPupils();
        if (key != previous || D.Name == "") D.Name = _holds.Single(h => h.Key == key).Name;
        if (pupils.Length != roster.Count) _notice = $"{pupils.Length - roster.Count} dubletter med samme Lectio-id er slået sammen.";
    });
    private Task ChangePlan(ChangeEventArgs args) => Run(async () =>
    {
        D.TemplateSlug = string.IsNullOrEmpty(args.Value?.ToString()) ? null : args.Value.ToString();
        _plan = null;
        D.Standards.Clear();
        var plan = CourseTemplateCatalog.Find(D.TemplateSlug);
        D.CourseTitle = plan?.Title ?? "";
        D.Goals = plan == null ? "" : string.Join("\n", plan.Goals);
        if (plan != null) await ReadPlan(false);
    });
    private Task LoadPlan(bool keep) => Run(() => ReadPlan(keep));
    private async Task ReadPlan(bool keep)
    {
        _plan = await Http.GetFromJsonAsync<GuidePlan>($"forloeb/guide/plan/{D.TemplateSlug}", Ct) ?? throw new JsonException();
        D.Standards = _plan.Quests.Select(q => (keep ? D.Standards.FirstOrDefault(x => x.Id == q.Id && x.Version == q.Version) : null)
            ?? new GuideQuest { Id = q.Id, Version = q.Version, Title = q.Title, Description = q.Description, Video = q.ProjectVideo }).ToList();
    }
    private Task Search() => Run(async () =>
    {
        _matches = await Http.GetFromJsonAsync<ElectiveLectioStudent[]>($"electives/lectio-students?q={Uri.EscapeDataString(_search.Trim())}", Ct) ?? [];
        if (_matches.Length == 0) _notice = "Ingen elever fundet.";
    });
    private Task Add(string name, string account) => Run(async () =>
    {
        name = name.Trim();
        account = account.Trim();
        if (name == "" || account == "") { _error = "Angiv navn og et Lectio-id eller Auth-id."; return; }
        var auth = Guid.TryParse(account, out var id);
        var pupil = new GuidePupil { Name = name, LectioId = auth ? null : account, UserSub = auth ? id :
            (await Resolve([account])).FirstOrDefault(l => l.LectioId.Equals(account, StringComparison.OrdinalIgnoreCase))?.AuthSub };
        if (pupil.UserSub == Guid.Empty || D.Pupils.Any(p => pupil.UserSub != null && p.UserSub == pupil.UserSub ||
            pupil.LectioId != null && string.Equals(p.LectioId, pupil.LectioId, StringComparison.OrdinalIgnoreCase)))
        { _error = "Tjek elevens id. Eleven må kun tilføjes én gang."; return; }
        D.Pupils.Add(pupil);
        AssignNewPupils();
        _name = _account = _search = "";
        _matches = [];
    });
    private void AssignNewPupils()
    {
        if (D.GroupMode is not ("solo" or "random")) return;
        foreach (var pupil in D.Pupils.Where(p => string.IsNullOrWhiteSpace(p.Group)))
        {
            var available = D.GroupMode == "random" ? D.Groups().Where(g => g.Count() < Math.Clamp(_size, 1, 100))
                .MinBy(g => g.Count())?.Key : null;
            pupil.Group = available ?? ProjectNames.Suggest(D.RequestId, D.Pupils.Select(p => p.Group));
        }
    }
    private void SuggestGroup(GuidePupil pupil)
    {
        var before = pupil.Group.Trim();
        var after = ProjectNames.Suggest(Guid.NewGuid(), D.Pupils.Select(p => p.Group));
        if (before == "") pupil.Group = after;
        else foreach (var member in D.Pupils.Where(p => p.Group.Trim().Equals(before, StringComparison.OrdinalIgnoreCase)))
            member.Group = after;
    }
    private void Distribute()
    {
        var list = D.Pupils.ToArray();
        if (D.GroupMode == "random") Random.Shared.Shuffle(list);
        var count = Math.Max(1, (int)Math.Ceiling(list.Length / (double)Math.Clamp(_size, 1, 100)));
        for (var i = 0; i < list.Length; i++)
            list[i].Group = D.GroupMode switch
            {
                "solo" => ProjectNames.Group(D.RequestId, i), "random" => ProjectNames.Group(D.RequestId, i % count),
                "manual" => list[i].Group, _ => ""
            };
    }
    private void SetDeadline(ChangeEventArgs e)
    {
        _deadline = e.Value?.ToString() ?? "";
        D.DeadlineUtc = HoldTime.TryUtc(_deadline, out var value) ? value : null;
    }
    private string? Validate(int step) => step switch
    {
        1 when D.Lectio && (D.LectioKey == "" || Existing.ContainsKey(D.LectioKey)) => "Vælg et Lectio-hold, der ikke allerede findes i LUP.",
        1 when string.IsNullOrWhiteSpace(D.Name) || D.EndsOn < D.StartsOn => "Angiv et holdnavn og kontrollér datoerne.",
        2 when D.TemplateSlug != null && (_plan == null || string.IsNullOrWhiteSpace(D.CourseTitle)) => "Hent undervisningsplanen og giv forløbet et navn.",
        2 when D.Standards.Any(q => q.Selected && string.IsNullOrWhiteSpace(q.Title)) => "Giv alle valgte quests et navn.",
        3 when D.Pupils.Count > 250 || D.Groups().Any(g => g.Count() > 100) => "Inddel højst 250 elever og højst 100 elever pr. gruppe.",
        3 when D.Pupils.Where(p => p.UserSub != null).GroupBy(p => p.UserSub).Any(g => g.Count() > 1) => "Flere elever deler konto. Kontrollér elevlisten.",
        3 when GroupCount > 0 && string.IsNullOrWhiteSpace(D.GroupSet) => "Angiv gruppesættets navn.",
        4 when D.SubjectName?.Trim().Length > 120 => "Fagets navn må højst være 120 tegn.",
        4 when D.TitlePattern.Split("{gruppe}").Length != 2 => "Skriv {gruppe} præcis én gang i projektnavnet.",
        4 when HasUnapproved => "Vælg godkendte skabeloner, eller brug din egen GitHub-forbindelse.",
        4 when GitChoices < 1 || D.TemplateNames().Length > 20 || D.TemplateNames().Any(n => n.Split('/').Length != 2 || n.Any(char.IsWhiteSpace)) => "Vælg standardrepo eller op til 20 offentlige skabeloner i formatet organisation/repo.",
        5 when !ProjectQuestChoices.Valid(D.ProjectQuests) => ProjectQuestChoices.WordError,
        5 when D.Video && (string.IsNullOrWhiteSpace(D.VideoTitle) || D.Xp <= 0 || D.Gold <= 0 || D.LimitToSet && string.IsNullOrWhiteSpace(D.GroupSet)) => "Kontrollér questens navn, gruppesæt og belønning.",
        5 when D.Video && _deadline.Length > 0 && D.DeadlineUtc == null => "Vælg en entydig frist i dansk tid.",
        5 when HasPublished && Linked && !D.PublishCourse => "Udgiv også forløbet, eller gem opgaverne som kladder.",
        _ => null
    };
    private void Go(int step) { D.Step = step; _error = _notice = null; _focus = true; }
    private Task SaveDraft() => Run(async () =>
    {
        using var response = await Http.PutAsJsonAsync("forloeb/guide/draft", D, Ct);
        if (!await Success(response)) return;
        D.DraftVersion = await response.Content.ReadFromJsonAsync<int>(Ct);
        _notice = "Kladde gemt. Du kan fortsætte fra Nyt hold.";
    });
    private Task Next() => Run(async () =>
    {
        if (D.Step == 3) D.NormalizeGeneratedGroups();
        for (var i = 1; i <= D.Step; i++)
            if (Validate(i) is string message) { Go(i); _error = message; return; }
        if (D.Step < 6) { Go(D.Step + 1); return; }
        using var response = await Http.PostAsJsonAsync(D.Lectio ? "forloeb/from-lectio" : "forloeb",
            new { D.Name, D.Description, D.TemplateSlug, lectioHoldKey = D.LectioKey, holdName = D.Name, setup = D }, Ct);
        if (!await Success(response)) return;
        var created = await response.Content.ReadFromJsonAsync<Created>(Ct) ?? throw new JsonException();
        if (!_life.IsCancellationRequested) Nav.NavigateTo(WorkspaceNavigation.View(created.Id, "projects"));
    });
    private async Task<bool> Success(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return true;
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        _error = Text(result, "error") switch
        {
            "invalid_git" => $"Kontrollér skabeloner og adgang til {ProjectGitDefaults.Organization} i trin 4.",
            "already_imported" => "Lectio-holdet er allerede knyttet til et hold i LUP.",
            "roster_changed" => "Elevlisten eller en kontotilknytning har ændret sig. Hent eleverne igen.",
            "standards_changed" => "En standardquest er ændret. Vælg planen igen.",
            "hold_template_goals_unavailable" => "Målpindene kunne ikke hentes. Gem en kladde, og prøv igen.",
            "draft_changed" => "En nyere kladde er gemt. Luk guiden, og genåbn den for at se kladden.",
            _ => "Holdet kunne ikke gemmes. Kontrollér felterne og tjek Mine hold før et nyt forsøg."
        };
        return false;
    }
    public void Dispose() { _life.Cancel(); _life.Dispose(); }
}
