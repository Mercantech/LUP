using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Components;

public partial class StudentCvEditor
{
    [Parameter, EditorRequired] public Guid Subject { get; set; }
    [Parameter] public bool OpenSamspil { get; set; }
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private readonly CancellationTokenSource _life = new();
    private StudentCv? _cv;
    private HashSet<string> _excluded = [];
    private Dictionary<string, string> _contributions = [];
    private string _name = "", _contact = "", _summary = "", _experience = "";
    private string _additionalSubjects = "";
    private CvSamspil? _samspil;
    private DateOnly? _educationStart, _educationEnd;
    private bool ValidEducation => _cv is not null && CvEducationDates.Valid(_educationStart, _educationEnd, _cv.Education.AsOf);
    private CvItem[] EducationItems()
    {
        var registered = _cv!.Education.Items;
        if (!string.IsNullOrWhiteSpace(_additionalSubjects))
            registered = [.. registered, new("education-own-subjects", "Øvrige fag oplyst af eleven", _additionalSubjects.Trim())];
        if (_educationStart is not DateOnly start || !ValidEducation) return registered;
        var elapsed = CvEducationDates.Duration(start, _educationEnd ?? _cv.Education.AsOf);
        return [new("education-own-dates", "Tid på uddannelsen",
            $"{elapsed} · {CvEducationDates.Range(start, _educationEnd)} · Oplyst af eleven"), .. registered];
    }
    private bool _dirty, _busy, _saved, _preview;
    private const string PhotoKey = "profile-photo";
    private bool ShowPhoto => !_excluded.Contains(PhotoKey);
    private string? _photo, _error;
    private bool _photoUnavailable;
    private (string Title, string Icon, CvItem[] Items, bool Work, string Empty)[] Sections => [
        ("Uddannelse og fag", "book", EducationItems(), false, "Der er ingen registrerede uddannelsesoplysninger at vise. Du kan selv angive din uddannelsesperiode."),
        ("Projekter og fagligt arbejde", "folder", _cv!.Work, true, "Dine afleverede quests, spilprojekter og gennemførte videnstjek vises her."),
        ("Opnåede badges", "star", _cv.Badges, false, "Her vises dine badges, når du har opnået dem.")];

    protected override Task OnInitializedAsync() => Load();

    private async Task Load()
    {
        _busy = true;
        _error = null;
        try
        {
            var cv = await Http.GetFromJsonAsync<StudentCv>("me/cv", _life.Token);
            if (cv?.Subject != Subject) { _error = "CV’et kunne ikke hentes for denne konto."; return; }
            _cv = cv;
            var draft = cv.Draft;
            (_name, _contact, _summary, _experience) = (draft.Name, draft.Contact, draft.Summary, draft.Experience);
            _additionalSubjects = draft.AdditionalSubjects ?? "";
            _samspil = draft.Samspil;
            (_educationStart, _educationEnd) = (draft.EducationStart, draft.EducationEnd);
            _contributions = draft.Contributions;
            _excluded = draft.Excluded.ToHashSet();
            _dirty = _saved = false;
            await LoadPhoto();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        { _error = "CV’et kunne ikke hentes. Prøv igen."; }
        finally { _busy = false; }
    }

    private async Task LoadPhoto()
    {
        _photo = null;
        _photoUnavailable = false;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            _photo = await Photos.Photo(Subject, timeout.Token);
            if (_photo is null && await Photos.OwnLectioId(timeout.Token) is string id)
                _photo = await Photos.LectioPhoto(id, timeout.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        { _photoUnavailable = true; }
    }

    private void Changed() { _dirty = true; _saved = false; }
    private void SetSamspil(CvSamspil? section)
    {
        _samspil = section;
        Changed();
    }
    private bool Included(CvItem item) => !_excluded.Contains(item.Id);
    private string? Contribution(string id) => _contributions.GetValueOrDefault(id);
    private void Toggle(string id, bool include)
    {
        if (include) _excluded.Remove(id); else _excluded.Add(id);
        Changed();
    }
    private void SetContribution(string id, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) _contributions.Remove(id); else _contributions[id] = text;
        Changed();
    }

    private async Task Save()
    {
        if (_cv is null || _busy || !_dirty || !ValidEducation) return;
        _busy = true;
        _error = null;
        try
        {
            var draft = new CvDraft(_name.Trim(), _contact.Trim(), _summary.Trim(), _experience.Trim(), [.. _excluded], _contributions,
                _educationStart, _educationEnd, _additionalSubjects.Trim(), _samspil);
            using var response = await Http.PutAsJsonAsync("me/cv", new SaveCv(Subject, _cv.Version, draft), _life.Token);
            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                _error = "Kladden er ændret i et andet vindue, eller kontoen er skiftet. Hent den gemte kladde igen.";
                return;
            }
            response.EnsureSuccessStatusCode();
            _cv = _cv with { Version = await response.Content.ReadFromJsonAsync<Guid>(_life.Token), Draft = draft };
            _dirty = false;
            _saved = true;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        { _error = "Kladden kunne ikke gemmes. Dine ændringer er stadig her."; }
        finally { _busy = false; }
    }

    private async Task Reload() { if (!_dirty || await Discard()) await Load(); }
    private ValueTask<bool> Discard() => Js.InvokeAsync<bool>("confirm", "Kassér dine ugemte ændringer i CV’et?");
    private async Task BeforeLeave(LocationChangingContext context)
    {
        if (_dirty && !await Discard()) context.PreventNavigation();
    }
    private async Task Print() => await Js.InvokeVoidAsync("print");
    public void Dispose() { _life.Cancel(); _life.Dispose(); }
}
