using System.Globalization;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.KnowledgeChecks;
using Microsoft.AspNetCore.Components;

namespace Mercantec.Tech.Web.Pages.KnowledgeChecks;

public partial class Results : IDisposable
{
    [Inject] private KnowledgeCheckClient Client { get; set; } = default!;
    [Inject] private AuthService Auth { get; set; } = default!;
    [Inject] private AuthRedirect Redirect { get; set; } = default!;
    [Inject] private ViewAsStudentContext ViewAs { get; set; } = default!;
    [Parameter] public Guid DistributionId { get; set; }

    private enum Section { Distribution, Participants, Review }
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private readonly Dictionary<(Guid Attempt, Guid Question), string> _comments = [];
    private (string? Account, Guid Publication)? _scope;
    private int _generation;
    private KnowledgeCheckReport? _report;
    private string? _error;
    private string? _message;
    private bool _loading;
    private bool _saving;
    private bool _confirmRelease;
    private Section _section;
    private string _sort = "mistakes";
    private bool _onlyMistakes;
    private string _participantSearch = "";
    private string _participantStatus = "";
    private string _reviewSearch = "";
    private Guid? _reviewQuestion;
    private (Guid Attempt, Guid Question)? _selected;

    private string? Account => Redirect.ShowsTeacherChrome ? Auth.Subject : null;
    private bool Busy => _loading || _saving;
    private string PublicationPath => $"publications/{DistributionId}";

    protected override void OnInitialized()
    {
        Auth.AuthStateChanged += ContextChanged;
        ViewAs.Changed += ContextChanged;
    }

    private void ContextChanged() => _ = InvokeAsync(async () =>
    {
        var loading = LoadScopeAsync();
        StateHasChanged();
        await loading;
        StateHasChanged();
    });

    protected override Task OnParametersSetAsync() => LoadScopeAsync();

    private Task LoadScopeAsync()
    {
        if (_scope == (Account, DistributionId)) return Task.CompletedTask;
        _scope = (Account, DistributionId);
        _generation++;
        _report = null;
        _loading = _saving = _confirmRelease = _onlyMistakes = false;
        _message = _error = null;
        _sort = "mistakes";
        _participantSearch = _participantStatus = "";
        ClearReviewFilters();
        _comments.Clear();
        return LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (Account is null || _loading) return;
        _loading = true;
        _error = null;
        var generation = _generation;
        try
        {
            var result = await Client.GetAsync<KnowledgeCheckReport>($"{PublicationPath}/report");
            if (_generation != generation) return;
            if (_report is null)
                _section = result.PendingGrades.Length > 0 ? Section.Review : Section.Distribution;
            _report = result;
            var pending = result.PendingGrades.Select(Key).ToHashSet();
            foreach (var key in _comments.Keys.Where(key => !pending.Contains(key)).ToArray())
                _comments.Remove(key);
            if (_reviewQuestion is Guid id && !pending.Any(key => key.Question == id))
                _reviewQuestion = null;
            if (result.Publication.FeedbackReleased) _confirmRelease = false;
        }
        catch (Exception ex) when (ex is KnowledgeCheckException or HttpRequestException or OperationCanceledException)
        {
            if (_generation != generation) return;
            _report = null;
            _error = ex is KnowledgeCheckException ? ex.Message : "Resultaterne kunne ikke hentes. Prøv igen.";
        }
        finally { if (_generation == generation) _loading = false; }
    }

    private Task ReleaseAsync() =>
        MutateAsync(HttpMethod.Post, $"{PublicationPath}/release-feedback", null, "Facit er frigivet.");

    private Task GradeAsync((Guid Attempt, Guid Question) key, bool correct) =>
        MutateAsync(HttpMethod.Put, $"{PublicationPath}/attempts/{key.Attempt}/grades/{key.Question}",
            new KnowledgeCheckGrade(correct, _comments.GetValueOrDefault(key)), "Vurderingen er gemt.");

    private async Task MutateAsync(HttpMethod method, string endpoint, object? data, string message)
    {
        if (Busy || Account is null || _report is null) return;
        var generation = _generation;
        _saving = true;
        _error = _message = null;
        try
        {
            await Client.SendAsync(method, endpoint, data);
            if (_generation != generation) return;
            _message = message;
            _confirmRelease = false;
            await LoadAsync();
        }
        catch (Exception ex) when (ex is KnowledgeCheckException or HttpRequestException or OperationCanceledException)
        {
            if (_generation == generation)
                _error = ex is KnowledgeCheckException ? ex.Message : "Ændringen kunne ikke gemmes. Prøv igen.";
        }
        finally { if (_generation == generation) _saving = false; }
    }

    private IEnumerable<(KnowledgeCheckQuestionReport Question, int Number)> Questions(KnowledgeCheckReport report)
    {
        var items = report.Questions.Select((q, index) => (Question: q, Number: index + 1));
        if (_onlyMistakes) items = items.Where(row => row.Question.CorrectCount < row.Question.GradedCount);
        return _sort switch
        {
            "mistakes" => items.OrderByDescending(row => row.Question.GradedCount - row.Question.CorrectCount),
            "rate" => items.OrderBy(row => row.Question.GradedCount == 0 ? double.MaxValue :
                (double)row.Question.CorrectCount / row.Question.GradedCount),
            _ => items
        };
    }

    private static string Percentage(int count, int total) =>
        total == 0 ? "–" : $"{Math.Round(100m * count / total, MidpointRounding.AwayFromZero)} %";

    private static bool Matches(string name, string search) =>
        Danish.CompareInfo.IndexOf(name, search.Trim(), CompareOptions.IgnoreCase) >= 0;

    private IEnumerable<KnowledgeCheckParticipant> Participants(KnowledgeCheckReport report) =>
        report.Participants.Where(p => (_participantStatus.Length == 0 || p.Status == _participantStatus)
            && Matches(p.DisplayName, _participantSearch));

    // The report covers the latest submission per student, but the queue includes earlier attempts too.
    private static (Guid Attempt, Guid Question) Key(KnowledgeCheckPendingGrade item) =>
        (item.AttemptId, item.QuestionId);

    private KnowledgeCheckPendingGrade[] Queue(KnowledgeCheckReport report) =>
        report.PendingGrades.Where(item => (_reviewQuestion is null || _reviewQuestion == item.QuestionId)
            && Matches(item.DisplayName, _reviewSearch)).ToArray();

    private void WriteComment((Guid Attempt, Guid Question) key, string comment)
    {
        _selected = key;
        _message = null;
        _comments[key] = comment;
    }

    private void ClearReviewFilters()
    {
        _reviewQuestion = null;
        _reviewSearch = "";
        _selected = null;
    }

    private void OpenReview(KnowledgeCheckPendingGrade item)
    {
        ClearReviewFilters();
        _selected = Key(item);
        _section = Section.Review;
    }

    private void ReviewQuestion(Guid questionId)
    {
        ClearReviewFilters();
        _reviewQuestion = questionId;
        _section = Section.Review;
    }

    public void Dispose()
    {
        _generation++;
        Auth.AuthStateChanged -= ContextChanged;
        ViewAs.Changed -= ContextChanged;
    }
}
