using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.KnowledgeChecks;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Pages.KnowledgeChecks;

public partial class Edit
{
    [Parameter] public Guid? Id { get; set; }
    [SupplyParameterFromQuery(Name = "hold")] public Guid? RequestedHoldId { get; set; }
    [SupplyParameterFromQuery(Name = "eksempel")] public string? Example { get; set; }

    private readonly List<KnowledgeCheckQuestion> _questions = [];
    private KnowledgeCheckHold[] _holds = [];
    private KnowledgeCheckPublicationView[] _publications = [];
    private Guid? _loadedRoute;
    private Guid? _draftId;
    private Guid? _holdId;
    private Guid? _confirmClose;
    private KnowledgeCheckPublish? _pendingPublication;
    private string _title = "";
    private string _description = "";
    private string _topic = "";
    private string _feedbackMode = "after-submit";
    private int? _minutes;
    private int? _maxAttempts = 1;
    private long? _revision;
    private string? _error;
    private string? _status;
    private bool _busy;
    private bool _loading;
    private bool _ready;
    private bool _dirty;
    private readonly Stack<(int Position, KnowledgeCheckQuestion Question)> _removed = [];
    private readonly Dictionary<(Guid Id, string Family), KnowledgeCheckQuestion> _previousTypes = [];
    private int _selected;
    private ElementReference _questionHeading;
    private ElementReference _publishHeading;
    private ElementReference _titleInput;
    private ElementReference _trialExit;
    private ElementReference _notice;
    private enum FocusTarget { Question, Trial, Notice, Publications }
    private FocusTarget? _focus;
    private bool _preview;
    private int _previewIndex;
    private KnowledgeCheckTrial? _trial;

    private bool CanManage => !ViewAs.IsActive && Redirect.CurrentAppRole() == AppRole.Underviser;

    protected override Task OnParametersSetAsync() => !_ready || _loadedRoute != Id ? LoadAsync() : Task.CompletedTask;

    private async Task LoadAsync()
    {
        if (!CanManage) return;
        _loading = true;
        _ready = false;
        _error = null;
        _status = null;
        var requested = Id;
        try
        {
            var indexTask = Client.GetAsync<KnowledgeCheckIndex>();
            var draftTask = requested is { } id ? LoadDraftAsync(id) : Task.FromResult<KnowledgeCheckDraftView?>(null);
            await Task.WhenAll(indexTask, draftTask);
            if (requested != Id) return;

            var index = await indexTask;
            var draft = await draftTask;
            _loadedRoute = requested;
            _holds = index.Holds;
            _holdId = _holds.Any(hold => hold.Id == RequestedHoldId) ? RequestedHoldId : null;
            _title = draft?.Title ?? "";
            _description = draft?.Description ?? "";
            _topic = draft?.Topic ?? "";
            _minutes = draft?.EstimatedMinutes;
            _trial = null;
            _removed.Clear();
            _previousTypes.Clear();
            _confirmClose = null;
            _dirty = false;
            _selected = 0;
            _maxAttempts = 1;
            _feedbackMode = "after-submit";
            _preview = false;
            _previewIndex = 0;
            _draftId = draft?.Id;
            _revision = draft?.Revision;
            _pendingPublication = null;
            _questions.Clear();
            if (draft is null && Example == "sprog")
            {
                _title = "Hvilket programmeringssprog er dette?";
                _topic = "Programmering";
                _questions.AddRange([
                    LanguageQuestion("for tal in range(3):\n    print(tal)", 0, "Kolon og indrykning afgrænser løkken i Python."),
                    LanguageQuestion("const tal = [1, 2, 3];\nconsole.log(tal.length);", 1, "const erklærer en variabel i JavaScript, og console.log skriver til konsollen."),
                    LanguageQuestion("SELECT navn FROM elever\nORDER BY navn;", 2, "SELECT og ORDER BY henter og sorterer rækker i SQL.")
                ]);
            }
            else _questions.AddRange(draft?.Questions ?? [NewQuestion()]);
            _publications = index.Publications.Where(item => item.CanManage && item.QuizId == _draftId).ToArray();
            _focus = Nav.ToAbsoluteUri(Nav.Uri).Fragment == "#udgivelser" && _publications.Length > 0
                ? FocusTarget.Publications : null;
            _ready = true;
        }
        catch (KnowledgeCheckException ex) { if (requested == Id) _error = ex.Message; }
        catch (HttpRequestException) { if (requested == Id) _error = "Kladden kunne ikke hentes. Prøv igen."; }
        finally { if (requested == Id) _loading = false; }
    }

    private async Task<KnowledgeCheckDraftView?> LoadDraftAsync(Guid id) => await Client.GetAsync<KnowledgeCheckDraftView>(id.ToString());

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_ready || _focus is not { } target) return;
        _focus = null;
        switch (target)
        {
            case FocusTarget.Question: await _questionHeading.FocusAsync(); break;
            case FocusTarget.Trial: await _trialExit.FocusAsync(); break;
            case FocusTarget.Notice: await _notice.FocusAsync(); break;
            case FocusTarget.Publications: await Js.InvokeVoidAsync("lupSectionUi.scrollToSection", "udgivelser", Nav.Uri); break;
        }
    }

    private async Task CheckNavigation(LocationChangingContext context)
    {
        if (_dirty && !await Js.InvokeAsync<bool>("confirm", "Forlad kladden uden at gemme dine ændringer?"))
            context.PreventNavigation();
    }

    private void MarkChanged()
    {
        _dirty = true;
        PublicationSettingsChanged();
    }

    private void PublicationSettingsChanged()
    {
        _error = _status = null;
        _pendingPublication = null;
    }

    private static KnowledgeCheckQuestion NormalizeQuestion(KnowledgeCheckQuestion q) => q with
    {
        Prompt = q.Prompt.Trim(),
        Options = q.Options.Select(text => text.Trim()).ToArray(),
        LearnMoreUrl = q.LearnMoreUrl?.Trim(),
        AcceptedAnswers = q.ManualGrading ? [] : q.AcceptedAnswers.Select(answer => answer.Trim()).Where(answer => answer.Length > 0).ToArray()
    };

    // Drafts may be incomplete. Match the API's stricter rules only for publication.
    private static string? QuestionIssue(KnowledgeCheckQuestion question, bool publish)
    {
        question = NormalizeQuestion(question);
        if (!KnowledgeCheckScoring.IsSafeLink(question.LearnMoreUrl ?? ""))
            return "Brug et link, der begynder med / eller https://.";
        if (question.Kind == "short" && !question.ManualGrading
            && (question.AcceptedAnswers.Length > 20 || question.AcceptedAnswers.Any(answer => answer.Length > 250)))
            return "Skriv højst 20 svar på højst 250 tegn hver.";
        if (!publish || KnowledgeCheckScoring.IsReady(question)) return null;
        if (question.Prompt.Length == 0) return "Skriv et spørgsmål.";
        if (question.Kind == "short")
            return "Tilføj et accepteret svar, eller vælg manuel vurdering.";
        if (question.Options.Any(string.IsNullOrWhiteSpace)) return "Udfyld alle svarmuligheder.";
        if (question.Options.Distinct(StringComparer.OrdinalIgnoreCase).Count() != question.Options.Length)
            return "Gør svarmulighederne forskellige.";
        if (question.Kind == "multiple" && question.CorrectOptions.Length < 2) return "Markér mindst to korrekte svar.";
        return "Markér det korrekte svar.";
    }

    private string? SettingsIssue(bool publish)
    {
        if (string.IsNullOrWhiteSpace(_title)) return "Giv videnstjekket en titel.";
        if (_minutes is < 1 or > 240) return "Vælg en varighed på 1 til 240 minutter.";
        if (!publish) return null;
        if (_questions.Count == 0) return "Tilføj mindst ét spørgsmål.";
        if (_holdId is null && _questions.Any(q => q.ManualGrading)) return "Vælg et hold for at kunne vurdere kortsvar manuelt.";
        if (_holdId is not null && _maxAttempts is < 1 or > 100) return "Vælg 1 til 100 forsøg, eller lad feltet stå tomt.";
        return null;
    }

    private async Task SaveAsync(bool publish)
    {
        if (_busy) return;
        _status = null;
        _error = SettingsIssue(publish);
        if (_error is not null)
        {
            if (string.IsNullOrWhiteSpace(_title)) await _titleInput.FocusAsync();
            else _focus = FocusTarget.Notice;
            return;
        }
        var invalid = _questions.FindIndex(q => QuestionIssue(q, publish) is not null);
        if (invalid >= 0)
        {
            SelectQuestion(invalid);
            _error = $"Spørgsmål {invalid + 1} mangler noget. {QuestionIssue(_questions[invalid], publish)}";
            return;
        }
        _busy = true;
        try
        {
            var payload = new KnowledgeCheckDraft(_title, _description, _topic, _minutes, _questions.Select(NormalizeQuestion).ToArray(), _revision);
            var draft = _draftId is { } id
                ? await Client.SendAsync<KnowledgeCheckDraftView>(HttpMethod.Put, id.ToString(), payload)
                : await Client.SendAsync<KnowledgeCheckDraftView>(HttpMethod.Post, "", payload);
            _draftId = draft.Id;
            _revision = draft.Revision;
            _dirty = false;
            _status = "Kladden er gemt.";

            if (publish)
            {
                var options = _holdId is { } hold
                    ? new KnowledgeCheckPublish(hold, _maxAttempts, _feedbackMode, draft.Revision)
                    : new KnowledgeCheckPublish(null, null, "after-submit", draft.Revision);
                var requestId = _pendingPublication is { } pending && pending with { RequestId = null } == options
                    ? pending.RequestId
                    : Guid.NewGuid();
                _pendingPublication = options = options with { RequestId = requestId };
                var result = await Client.SendAsync<KnowledgeCheckPublicationView>(HttpMethod.Post, $"{draft.Id}/publish", options);
                _publications = [result, .. _publications.Where(item => item.Id != result.Id)];
                _pendingPublication = null;
                _status = "Videnstjekket er udgivet.";
            }
            if (Id is null)
            {
                _loadedRoute = draft.Id;
                Nav.NavigateTo($"/videnstjek/rediger/{draft.Id}{(RequestedHoldId is Guid requested ? $"?hold={requested:D}" : "")}", replace: true);
            }
        }
        catch (KnowledgeCheckException ex) { _error = ex.Message; }
        catch (HttpRequestException) { _error = "Ændringen kunne ikke gemmes. Prøv igen."; }
        finally { _busy = false; _focus = FocusTarget.Notice; }
    }

    private async Task CloseAsync(Guid id)
    {
        if (_busy) return;
        _busy = true;
        _error = null;
        _status = null;
        try
        {
            var result = await Client.SendAsync<KnowledgeCheckPublicationView>(HttpMethod.Post, $"publications/{id}/close");
            _publications = _publications.Select(item => item.Id == result.Id ? result : item).ToArray();
            _confirmClose = null;
            _status = "Udgivelsen er lukket.";
        }
        catch (KnowledgeCheckException ex) { _error = ex.Message; }
        catch (HttpRequestException) { _error = "Udgivelsen kunne ikke lukkes. Prøv igen."; }
        finally { _busy = false; if (_error is not null) _focus = FocusTarget.Notice; }
    }

    private static KnowledgeCheckQuestion NewQuestion() => new(Guid.NewGuid(), "single", "", ["", ""], [], [], false, "", null);
    private static KnowledgeCheckQuestion LanguageQuestion(string code, int answer, string explanation) =>
        new(Guid.NewGuid(), "single", $"Hvilket sprog er dette?\n```\n{code}\n```", ["Python", "JavaScript", "SQL"],
            [answer], [], false, explanation, null);

    private void AddQuestion()
    {
        if (_questions.Count >= 60) return;
        _questions.Add(NewQuestion());
        MarkChanged();
        SelectQuestion(_questions.Count - 1);
    }

    private void Duplicate()
    {
        if (_questions.Count >= 60) return;
        // The editing helpers replace arrays rather than modifying them in place.
        _questions.Insert(_selected + 1, _questions[_selected] with { Id = Guid.NewGuid() });
        MarkChanged();
        SelectQuestion(_selected + 1);
    }

    private void SelectQuestion(int index)
    {
        if (index < 0 || index >= _questions.Count) return;
        _selected = _previewIndex = index;
        _focus = FocusTarget.Question;
    }

    private static string KindLabel(KnowledgeCheckQuestion question) => question.Kind switch
    {
        "multiple" => "Flere korrekte valg",
        "boolean" => "Sandt eller falsk",
        "short" => question.ManualGrading ? "Kortsvar med vurdering" : "Kortsvar",
        _ => "Ét korrekt valg"
    };

    private static string PromptSummary(KnowledgeCheckQuestion question)
    {
        var prompt = question.Prompt.Trim();
        // In code exercises the introductory question is often identical on every item.
        var fence = prompt.IndexOf("```", StringComparison.Ordinal);
        var start = fence >= 0 ? prompt.IndexOf('\n', fence) : -1;
        if (start >= 0 && start + 1 < prompt.Length)
            prompt = prompt[(start + 1)..].Trim();
        prompt = prompt.Replace("`", "").Trim();
        return prompt.Length == 0 ? "Nyt spørgsmål" : prompt.Length > 80 ? prompt[..80] + "…" : prompt;
    }

    private void EndTrial()
    {
        _trial = null;
        if (_questions.Count > 0) _focus = FocusTarget.Question;
    }

    private void StartTrial()
    {
        if (!CanManage || _busy) return;
        // Freeze the unsaved draft so trying the questions never changes or publishes it.
        var questions = _questions.Select(NormalizeQuestion).ToArray();
        _focus = FocusTarget.Trial;
        _trial = new(string.IsNullOrWhiteSpace(_title) ? "Videnstjek" : _title.Trim(), questions,
            _holdId is not null && _feedbackMode == "manual", _holdId is null);
    }

    private void TogglePreview()
    {
        _preview = !_preview;
        _previewIndex = _selected;
    }

    private void Remove(int index)
    {
        _removed.Push((index, _questions[index]));
        _questions.RemoveAt(index);
        MarkChanged();
        if (_questions.Count == 0)
        {
            _selected = _previewIndex = 0;
            _preview = false;
            return;
        }
        SelectQuestion(Math.Min(index, _questions.Count - 1));
    }

    private void Restore()
    {
        if (_questions.Count >= 60 || !_removed.TryPop(out var removal)) return;
        var index = Math.Min(removal.Position, _questions.Count);
        _questions.Insert(index, removal.Question);
        MarkChanged();
        SelectQuestion(index);
    }

    private void Move(int index, int direction)
    {
        var destination = index + direction;
        if (destination < 0 || destination >= _questions.Count) return;
        (_questions[index], _questions[destination]) = (_questions[destination], _questions[index]);
        MarkChanged();
        SelectQuestion(destination);
    }

    private void Update(int index, Func<KnowledgeCheckQuestion, KnowledgeCheckQuestion> apply)
    {
        _questions[index] = apply(_questions[index]);
        MarkChanged();
    }

    private void ChangeKind(int index, string kind) => Update(index, question =>
    {
        // A temporary change of question type must not wipe the teacher's options.
        static string Family(string type) => type is "single" or "multiple" ? "choices" : type;
        _previousTypes[(question.Id, Family(question.Kind))] = question;
        if (question.Kind == "multiple") _previousTypes[(question.Id, "multiple")] = question;
        if (_previousTypes.TryGetValue((question.Id, Family(kind)), out var previous))
        {
            var correct = previous.CorrectOptions;
            if (kind == "single") correct = correct.Take(1).ToArray();
            if (kind == "multiple" && _previousTypes.TryGetValue((question.Id, "multiple"), out var multi)
                && previous.Options.SequenceEqual(multi.Options) && correct.SequenceEqual(multi.CorrectOptions.Take(1)))
                correct = multi.CorrectOptions;
            return question with
            {
                Kind = kind, Options = previous.Options, OptionExplanations = previous.OptionExplanations,
                CorrectOptions = correct, AcceptedAnswers = previous.AcceptedAnswers, ManualGrading = previous.ManualGrading
            };
        }
        return question with
        {
            Kind = kind,
            Options = kind switch { "boolean" => ["Sandt", "Falsk"], "short" => [], _ => ["", ""] },
            CorrectOptions = [],
            AcceptedAnswers = [],
            ManualGrading = false,
            OptionExplanations = null
        };
    });

    private void ChangeOption(int index, int choice, string text) => Update(index, question =>
    {
        var options = (string[])question.Options.Clone();
        options[choice] = text;
        return question with { Options = options };
    });

    private void ChangeOptionExplanation(int index, int choice, string text) => Update(index, question =>
    {
        var explanations = question.OptionExplanations?.ToArray() ?? Enumerable.Repeat("", question.Options.Length).ToArray();
        explanations[choice] = text;
        return question with { OptionExplanations = explanations };
    });

    private void AddOption(int index) => Update(index, question => question with
    {
        Options = [.. question.Options, ""],
        OptionExplanations = question.OptionExplanations is { } explanations ? [.. explanations, ""] : null
    });

    private void RemoveOption(int index, int choice) => Update(index, question => question with
    {
        Options = question.Options.Where((_, position) => position != choice).ToArray(),
        OptionExplanations = question.OptionExplanations?.Where((_, position) => position != choice).ToArray(),
        CorrectOptions = question.CorrectOptions.Where(position => position != choice)
            .Select(position => position > choice ? position - 1 : position).ToArray()
    });

    private void ChangeCorrect(int index, int choice, bool selected) => Update(index, question => question with
    {
        CorrectOptions = question.Kind != "multiple"
            ? [choice]
            : selected ? [.. question.CorrectOptions.Append(choice).Distinct().Order()] : question.CorrectOptions.Where(value => value != choice).ToArray()
    });

    private static string Text(ChangeEventArgs args) => args.Value?.ToString() ?? "";
}
