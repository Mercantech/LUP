using System.Globalization;
using System.Net;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Learning;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Components;

public partial class ProjectDailyLog : IDisposable
{
    [Parameter, EditorRequired] public Guid ProjectId { get; set; }
    [Parameter] public bool CanManage { get; set; }
    [Inject] private LearningClient Client { get; set; } = null!;
    [Inject] private IJSRuntime Js { get; set; } = null!;

    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private sealed record Draft(string Text, int Version);
    private readonly Dictionary<(Guid Member, DateOnly Date), Draft> _drafts = [];
    private (Guid Member, DateOnly Date) Key => (_book!.MemberId!.Value, _book.Date);
    private (Guid? Member, DateOnly? Day)? _retry;
    private (Guid Project, bool Teacher)? _loaded;
    private ProjectLogbook? _book;
    private CancellationTokenSource? _request;
    private string? _error, _notice;
    private bool _busy, _saving;
    private ProjectLogMember? Member => _book?.Members.FirstOrDefault(m => m.Id == _book.MemberId);
    private bool Own => !CanManage && Member is { IsMe: true, Former: false };
    private bool CanEdit => Own && _book is { CanWrite: true } b && b.Date >= b.StartsOn && b.Date <= b.EndsOn && b.Date <= b.Today;
    private Draft? Pending => _book?.MemberId == null ? null : _drafts.GetValueOrDefault(Key);
    private bool Conflict => Pending is { } draft && draft.Version != _book!.Version;
    private bool Valid => Text.Length <= SaveProjectLog.MaxLength && !Text.Contains('\0') && ProjectQuestWords.HasEnough(Text, 1);
    private HashSet<DateOnly> DraftDays => _drafts.Keys.Where(k => k.Member == _book?.MemberId).Select(k => k.Date).ToHashSet();
    private string Text
    {
        get => Pending?.Text ?? _book?.Text ?? "";
        set
        {
            if (_busy || !CanEdit) return;
            _notice = _error = null;
            _retry = null;
            if (value == _book!.Text) _drafts.Remove(Key);
            else _drafts[Key] = new(value, Pending?.Version ?? _book.Version);
        }
    }

    protected override Task OnParametersSetAsync()
    {
        if (_loaded == (ProjectId, CanManage)) return Task.CompletedTask;
        _loaded = (ProjectId, CanManage);
        Cancel();
        _book = null;
        _drafts.Clear();
        return Load();
    }

    private Task PickMember(Guid memberId) => Load(memberId, _book is { } b && b.Date >= b.StartsOn && b.Date <= b.EndsOn ? b.Date : null);
    private Task PickDay(DateOnly date) => Load(_book?.MemberId, date);
    private Task Retry() => Load(_retry?.Member, _retry?.Day);
    private async Task Load(Guid? member = null, DateOnly? day = null)
    {
        if (_busy) return;
        var ct = StartRequest(false);
        try { await Read(member, day, ct); }
        catch (Exception ex) when (IsRequestError(ex))
        {
            if (ct.IsCancellationRequested) return;
            _retry = (member, day);
            if (NoAccess(ex))
            {
                _book = null;
                _retry = (null, null);
                _error = "Logbogen er ikke tilgængelig. Kontrollér din adgang til projektet.";
            }
            else _error = "Vi kunne ikke hente den valgte log. Prøv igen.";
        }
        finally { if (!ct.IsCancellationRequested) _busy = false; }
    }

    private async Task Read(Guid? member, DateOnly? day, CancellationToken ct)
    {
        var book = await Client.GetProjectLogbook(ProjectId, member, day, ct);
        if (ct.IsCancellationRequested) return;
        _book = book;
        if (Pending is { } draft && draft.Text == book.Text) _drafts.Remove(Key);
    }

    private async Task Save()
    {
        if (_busy || !CanEdit || !Valid || Conflict || Pending is not { } draft || _book == null) return;
        var ct = StartRequest(true);
        var key = Key;
        try
        {
            var updated = await Client.SaveProjectLogbook(ProjectId, new(key.Member, key.Date, draft.Text, draft.Version), ct);
            if (ct.IsCancellationRequested) return;
            _book = updated;
            _drafts.Remove(key);
            _notice = updated.AwardedNow && updated.Date == updated.Today && updated.CompletedToday
                ? $"Dagens quest er løst. Du fik {updated.RewardXp} XP og {updated.RewardGold} guld."
                : "Din log er gemt.";
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
        {
            if (ct.IsCancellationRequested) return;
            try
            {
                await Read(key.Member, key.Date, ct);
                if (ct.IsCancellationRequested) return;
                if (Pending == null) _notice = "Din log er allerede gemt.";
                else if (!Conflict) _error = "Dagen er ændret. Tjek datoen og din kladde, før du gemmer igen.";
            }
            catch (Exception error) when (IsRequestError(error))
            {
                if (ct.IsCancellationRequested) return;
                _retry = key;
                _error = "Loggen er ændret. Hent den seneste version. Din kladde er bevaret.";
                if (NoAccess(error)) _book = null;
            }
        }
        catch (Exception ex) when (IsRequestError(ex))
        {
            if (ct.IsCancellationRequested) return;
            if (NoAccess(ex))
            {
                _book = null;
                _retry = (null, null);
                _error = "Du har ikke længere skriveadgang. Kontrollér din adgang, og prøv igen.";
            }
            else _error = ex is HttpRequestException { StatusCode: HttpStatusCode.BadRequest }
                ? "Skriv mindst ét ord i din log, og prøv igen."
                : "Loggen kunne ikke gemmes. Din kladde er bevaret. Prøv at gemme igen.";
        }
        finally { if (!ct.IsCancellationRequested) _busy = _saving = false; }
    }

    private void KeepDraft()
    {
        if (CanEdit && Conflict) _drafts[Key] = new(Text, _book!.Version);
        _notice = "Din kladde er klar. Gem for at erstatte den seneste version.";
    }

    private void Discard()
    {
        _drafts.Remove(Key);
        _notice = "Den gemte tekst vises nu.";
        _error = null;
    }

    private async Task BeforeNavigation(LocationChangingContext context)
    {
        if (_drafts.Count > 0 && !await Js.InvokeAsync<bool>("confirm", "Du har ugemte logbogskladder. Vil du forlade siden og miste dem?"))
            context.PreventNavigation();
    }

    private CancellationToken StartRequest(bool saving)
    {
        Cancel();
        _request = new();
        _saving = saving;
        _busy = true;
        _notice = _error = null;
        _retry = null;
        return _request.Token;
    }

    private static bool IsRequestError(Exception ex) => ex is HttpRequestException or OperationCanceledException or LearningException or JsonException;
    private static bool NoAccess(Exception ex) => ex is HttpRequestException { StatusCode: HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden };
    private void Cancel()
    {
        _request?.Cancel();
        _request?.Dispose();
        _request = null;
        _busy = _saving = false;
    }

    public void Dispose() => Cancel();
}
