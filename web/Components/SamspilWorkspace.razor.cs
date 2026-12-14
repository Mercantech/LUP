using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Components;

public partial class SamspilWorkspace
{
    [Parameter, EditorRequired] public Guid Subject { get; set; }
    [Parameter] public string? Section { get; set; }
    [Parameter] public string? TypeCode { get; set; }
    [Parameter] public int Topic { get; set; }
    private static readonly string[][] Groups =
    [
        ["INTP", "ENFP", "ISFJ", "ISTP"],
        ["ENTJ", "INFJ", "ISTJ", "ESFP"],
        ["INTJ", "ENFJ", "ESFJ", "ESTP"],
        ["ENTP", "INFP", "ESTJ", "ISFP"]
    ];
    private static readonly string[] Symbols = ["book", "people", "rocket"];
    private int _topic = 1, _group;
    private void MoveGroup(int delta) => _group = (_group + delta + Groups.Length) % Groups.Length;

    private readonly CancellationTokenSource _life = new();
    private SamspilAttempt? _attempt;
    private SamspilResult? _summary;
    private Guid _submissionId;
    private int[] _draft = [];
    private string? _loadError, _saveError, _lastPage;
    private bool _draftReady, _saving, _loading, _justSaved;
    private int _visit;
    private string DraftKey => $"samspil:{Subject:D}:{SamspilTest.Instrument}";
    private string SubmissionKey => $"{DraftKey}:submission";
    private string StartLabel => _draft.Length > 0 ? "Fortsæt testen" : _summary is null ? "Start testen" : "Tag testen igen";
    private static string Date(SamspilResult record) => record.CreatedAt.ToLocalTime().ToString("d. MMM yyyy", CultureInfo.GetCultureInfo("da-DK"));

    protected override Task OnParametersSetAsync()
    {
        var page = Section ?? "";
        if (_lastPage == page) return Task.CompletedTask;
        _lastPage = page;
        return LoadAsync();
    }

    private async Task LoadAsync()
    {
        var visit = ++_visit;
        _saveError = _loadError = null;
        _loading = false;
        if (Section is "typer" or "software") return;
        if (_justSaved && Section == "resultat")
        {
            _justSaved = false;
            return;
        }
        _draftReady = false;
        _loading = true;
        try
        {
            var draft = await ReadDraft();
            if (visit != _visit) return;
            _draft = draft;
            _draftReady = true;
            if (Section == "test") return;
            _attempt = null;
            var detail = Section == "resultat";
            using var request = Request(HttpMethod.Get, detail ? "me/samspil/test" : "me/samspil");
            using var response = await Http.SendAsync(request, _life.Token);
            if (visit != _visit) return;
            response.EnsureSuccessStatusCode();
            if (detail)
            {
                var attempt = await ReadAttempt(response);
                if (visit != _visit) return;
                _attempt = attempt;
                _summary = attempt.Result;
            }
            else
            {
                var profile = await response.Content.ReadFromJsonAsync<SamspilProfile>(_life.Token);
                if (visit != _visit) return;
                if (profile?.Subject != Subject || (profile.Result is { } result && !SamspilResult.IsValidCode(result.Code)))
                    throw new JsonException();
                _summary = profile.Result;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException or NotSupportedException)
        {
            if (visit == _visit) _loadError = "Vi kunne ikke hente dit gemte resultat lige nu.";
        }
        finally { if (visit == _visit) _loading = false; }
    }

    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add(ProfileNameRules.SubjectHeader, Subject.ToString());
        return request;
    }

    private async Task<SamspilAttempt> ReadAttempt(HttpResponseMessage response)
    {
        var attempt = await response.Content.ReadFromJsonAsync<SamspilAttempt>(_life.Token);
        if (attempt?.Subject != Subject || attempt.Answers is null || attempt.Scores is null ||
            attempt.Result is { } result && (!SamspilResult.IsValidCode(result.Code) ||
                attempt.Scores.Length != 5 || attempt.Scores.Any(x => x is < 0 or > 100) ||
                !SamspilTest.ValidAnswers(attempt.Answers) || result.Length != attempt.Answers.Length))
            throw new JsonException();
        return attempt;
    }

    private async Task<int[]> ReadDraft()
    {
        try
        {
            var saved = await Js.InvokeAsync<string?>("sessionStorage.getItem", DraftKey);
            if (saved is null) return _draft;
            var values = JsonSerializer.Deserialize<int[]>(saved);
            return values is not null && values.Length <= SamspilTest.Questions.Count &&
                values.All(a => a is >= -3 and <= 3) ? values : [];
        }
        catch (Exception ex) when (ex is JSException or JsonException) { return _draft; }
    }

    private async Task SetDraft(int[] answers)
    {
        _draft = answers;
        _submissionId = Guid.Empty;
        try
        {
            if (answers.Length == 0) await Js.InvokeVoidAsync("sessionStorage.removeItem", DraftKey);
            else await Js.InvokeVoidAsync("sessionStorage.setItem", DraftKey, JsonSerializer.Serialize(answers));
            await Js.InvokeVoidAsync("sessionStorage.removeItem", SubmissionKey);
        }
        catch (JSException) { /* Keep this component's in-memory copy. */ }
    }

    // The API also binds the id to the subject and answers. A lost response
    // followed by a page reload must retry the same submission.
    private async Task<Guid> SubmissionId()
    {
        if (_submissionId != Guid.Empty) return _submissionId;
        try
        {
            var stored = await Js.InvokeAsync<string?>("sessionStorage.getItem", SubmissionKey);
            if (Guid.TryParse(stored, out var id) && id != Guid.Empty) return _submissionId = id;
            _submissionId = Guid.NewGuid();
            await Js.InvokeVoidAsync("sessionStorage.setItem", SubmissionKey, _submissionId.ToString());
        }
        catch (JSException) { if (_submissionId == Guid.Empty) _submissionId = Guid.NewGuid(); }
        return _submissionId;
    }

    private async Task Restart()
    {
        if (!await Js.InvokeAsync<bool>("confirm", "Slet de ufærdige svar og start forfra? Dit gemte resultat bevares.")) return;
        await SetDraft([]);
        Nav.NavigateTo("/samspil/test");
    }

    private async Task Extend()
    {
        if (_attempt?.Result is null || _attempt.Answers.Length >= SamspilTest.Questions.Count) return;
        if (_draft.Length > 0 && !await Js.InvokeAsync<bool>("confirm", "Erstat din kladde med svarene fra den gemte test?")) return;
        await SetDraft(_attempt.Answers);
        Nav.NavigateTo("/samspil/test");
    }

    private void Pause(int[] answers)
    {
        _draft = answers;
        Nav.NavigateTo("/samspil");
    }

    private async Task Finish(int[] answers)
    {
        if (_saving || !SamspilTest.ValidAnswers(answers)) return;
        _saving = true;
        _saveError = null;
        var visit = _visit;
        try
        {
            var id = await SubmissionId();
            if (visit != _visit) return;
            using var request = Request(HttpMethod.Put, "me/samspil/test");
            request.Content = JsonContent.Create(new SamspilSubmission(id, SamspilTest.Instrument, answers));
            using var response = await Http.SendAsync(request, _life.Token);
            if (visit != _visit) return;
            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                _saveError = "Kontoen er skiftet. Åbn testen igen på din egen konto.";
                return;
            }
            response.EnsureSuccessStatusCode();
            var saved = await ReadAttempt(response);
            if (visit != _visit) return;
            if (saved.Result is null || !saved.Answers.SequenceEqual(answers)) throw new JsonException();
            _attempt = saved;
            _summary = saved.Result;
            await SetDraft([]);
            if (visit != _visit) return;
            _justSaved = true;
            Nav.NavigateTo("/samspil/resultat", replace: true);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException or NotSupportedException)
        {
            if (visit == _visit) _saveError = "Vi kunne ikke bekræfte gemningen. Dine svar er stadig her. Prøv igen.";
        }
        finally { _saving = false; }
    }

    public void Dispose()
    {
        _visit++;
        _life.Cancel();
        _life.Dispose();
    }
}
