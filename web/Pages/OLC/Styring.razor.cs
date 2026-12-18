using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.Emojis;
using Mercantec.Tech.Web.Learning;
using Mercantec.Tech.Web.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Pages.OLC;

public partial class Styring : IDisposable
{
    [Inject] private AuthService Auth { get; set; } = default!;
    [Inject] private AuthRedirect Redirect { get; set; } = default!;
    [Inject] private ViewAsStudentContext ViewAs { get; set; } = default!;
    [Inject] private HttpClient Http { get; set; } = default!;
    [Inject] private IJSRuntime Js { get; set; } = default!;
    private enum Section { Content, Message, Theme }
    private Section _section;
    private int? _online;
    private ElementReference _messageInput, _devices, _heading;
    private bool _focusMessage;
    private string? _emojiError;

    private const string Endpoint = "olc/control";
    private static readonly ThemeDefinition[] Themes =
    [
        new("local", "På skærmen", "screen", "Hver skærm bruger sit eget gemte LUP-tema."),
        new("month", "Følg måneden", "calendar", "Sæsonens tema vises automatisk, når der er ét."),
        .. ThemeCatalog.All
    ];

    private CancellationTokenSource? _session;
    private OlcDisplaySettings _draft = OlcDisplaySettings.Default;
    private OlcDisplaySettings? _saved, _latest;
    private int _duration = 30;
    private bool _saving, _loading, _sent, _disposed;
    private string? _error, _subject;
    private static readonly OlcPanel[] Panels = Enum.GetValues<OlcPanel>();
    private static readonly OlcExtras Defaults = new();
    private bool HasPanel => Panels.Any(p => _draft.Visible(p) && (p != OlcPanel.Message || _duration == 0));
    private bool HasMessage => _draft.Visible(OlcPanel.Message);
    private bool ValidMessage => _draft.Message is not { } m ||
        (m.Length <= 140 && !m.Any(c => char.IsControl(c) || c is '<' or '>'));
    private bool CanEdit => Auth.IsInitialized && Redirect.ShowsTeacherChrome;
    private bool Dirty => _draft != _saved || (HasMessage && _duration != DurationOf(_saved));
    private bool CanSave => CanEdit && _saved is not null && _latest is null && !_saving && PublishHint is null;
    private string? PublishHint
    {
        get
        {
            if (!ValidMessage) return "Ret fællesbeskeden under Besked.";
            if (!HasPanel) return HasMessage ? "Vælg en fast besked eller et andet kort." : "Vælg mindst ét kort.";
            if (_draft.Extras is { } extras && !extras.IsValid())
                return !OlcExtras.ValidUrl(extras.QrUrl) || !OlcExtras.ValidTitle(extras.QrTitle)
                    ? "Tjek QR-linket under Indhold." : "Tjek fokusuret under Indhold.";
            return _draft.Layout?.IsValid(_draft) == false ? "Vælg et andet layout." : null;
        }
    }
    private static int DurationOf(OlcDisplaySettings? value) =>
        value?.Message is null ? 30 : value.MessageUntil is null ? 0 : -1;

    private string? PreviewMessageUntil => _duration switch
    {
        -1 when _draft.MessageUntil is { } end => HoldTime.Local(end).ToString("HH.mm"),
        > 0 => HoldTime.Local(DateTimeOffset.UtcNow.AddMinutes(_duration)).ToString("HH.mm"),
        _ => null
    };

    private string ThemeHint => _draft.Theme switch
    {
        "local" => Themes[0].Description + " Farverne her er et eksempel.",
        "month" => Themes[1].Description + " Ellers bruges skærmens eget tema.",
        "system" => "Følger hver skærms lyse eller mørke indstilling.",
        _ => "Temaet gælder for infoskærmene. Dit eget LUP-tema er uændret."
    };

    private string PreviewPalette => _draft.Theme == "month"
        ? HoldTime.Local(DateTimeOffset.UtcNow).Month switch
        {
            1 => "newyear", 2 => "valentine", 4 => "easter", 12 => "christmas", _ => "local"
        }
        : _draft.Theme;

    protected override Task OnInitializedAsync()
    {
        Auth.AuthStateChanged += AccountChanged;
        ViewAs.Changed += AccountChanged;
        return Load();
    }

    private void AccountChanged() => _ = InvokeAsync(async () =>
    {
        if (_disposed || (_subject == Auth.Subject && CanEdit == (_session is not null))) return;
        var loading = Load();
        StateHasChanged();
        await loading;
        StateHasChanged();
    });

    private async Task Load()
    {
        _session?.Cancel();
        _session?.Dispose();
        _session = null;
        _subject = Auth.Subject;
        _section = Section.Content;
        _online = null;
        _focusMessage = false;
        _draft = OlcDisplaySettings.Default;
        _emojiError = null;
        _saved = _latest = null;
        _loading = _saving = _sent = false;
        _error = null;
        if (!CanEdit) return;

        _session = new CancellationTokenSource();
        var ct = _session.Token;
        _loading = true;
        try
        {
            using var response = await Http.GetAsync(Endpoint, ct);
            if (!response.IsSuccessStatusCode)
            {
                if (!ct.IsCancellationRequested) _error = Failure(response.StatusCode);
                return;
            }
            var value = await ReadSettings(response, ct);
            if (ct.IsCancellationRequested) return;
            _saved = value;
            Undo();
            _ = ObserveExpiry(ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            if (!ct.IsCancellationRequested) _error = "Indstillingerne kunne ikke hentes. Prøv igen.";
        }
        finally { if (!ct.IsCancellationRequested) _loading = false; }
    }

    private async Task ObserveExpiry(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        var wasRunning = false;
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                var running = _draft.Extras is { ShowTimer: true, TimerEnd: { } deadline } && deadline > DateTimeOffset.UtcNow;
                if (running || wasRunning) StateHasChanged();
                wasRunning = running;
                if (_saving || _saved?.MessageUntil is not { } end || end > DateTimeOffset.UtcNow) continue;
                // Keep a newly edited message even if the one on the display just expired.
                if (_duration == -1 && _draft.Message == _saved.Message) RemoveMessage();
                else if (_duration == -1) SetDuration(30);
                _saved = _saved with { Message = null, MessageUntil = null };
                StateHasChanged();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private void EditMessage()
    {
        _section = Section.Message;
        _focusMessage = true;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_focusMessage) return;
        _focusMessage = false;
        await _messageInput.FocusAsync();
    }

    private void Change(OlcDisplaySettings value)
    {
        _emojiError = null;
        _sent = false;
        _error = null;
        _draft = value;
    }

    private void ChangeExtras(OlcExtras extras)
    {
        var next = _draft with { Extras = extras == Defaults && _saved?.Extras is null ? null : extras };
        Change(Panels.Any(panel => next.Visible(panel) != _draft.Visible(panel))
            ? OlcDesigner.WithVisibility(_draft, next) : next);
    }

    private async Task InsertMessageEmoji(CustomEmojiItem emoji)
    {
        if (!CanEdit || _saving || _session is null) return;
        var ct = _session.Token;
        try
        {
            await using var module = await Js.InvokeAsync<IJSObjectReference>("import", ct, "/js/olc-message.js");
            if (!await module.InvokeAsync<bool>("insertEmoji", ct, _messageInput, emoji.Name))
                _emojiError = "Der er ikke plads til hele emojien. Forkort beskeden, og prøv igen.";
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (JSException) { _emojiError = "Emojien kunne ikke indsættes. Prøv igen."; }
    }

    private void SetMessage(string? text)
    {
        if (string.IsNullOrEmpty(text)) RemoveMessage();
        else
        {
            var next = _draft with { Message = text };
            Change(HasMessage == next.Visible(OlcPanel.Message) ? next : OlcDesigner.WithVisibility(_draft, next));
        }
    }

    private void RemoveMessage()
    {
        _duration = 30;
        Change(OlcDesigner.WithVisibility(_draft, _draft with { Message = null, MessageUntil = null }));
    }

    private void SetDuration(int minutes)
    {
        _duration = minutes;
        Change(_draft);
    }

    private void Reset()
    {
        _duration = 30;
        Change(OlcDisplaySettings.Default with { Revision = _draft.Revision, Extras = _saved?.Extras?.Audio is { } audio
            ? new OlcExtras(Audio: audio) : null });
    }

    private void Undo()
    {
        if (_saved is null) return;
        _duration = DurationOf(_saved);
        Change(_saved);
    }

    private void ResolveConflict(bool keepDraft)
    {
        if (_latest is null) return;
        _saved = _latest;
        _latest = null;
        if (!keepDraft) Undo();
        else
        {
            if (_duration == -1 && _draft.MessageUntil <= DateTimeOffset.UtcNow) _duration = 30;
            // A timer command from a stale draft must not pause a different session.
            var extras = _draft.Extras;
            if (extras is { ShowTimer: true } && extras.TimerAction is not "start")
                extras = extras with
                {
                    TimerEnd = _saved.Extras?.TimerEnd,
                    PausedSeconds = _saved.Extras?.PausedSeconds,
                    TimerMinutes = _saved.Extras?.TimerMinutes ?? extras.TimerMinutes,
                    TimerAction = null
                };
            Change(WithAudio(_draft with { Revision = _saved.Revision, Extras = extras }, _saved.Extras?.Audio));
        }
    }

    private static OlcDisplaySettings WithAudio(OlcDisplaySettings value, OlcRoomAudio? audio) =>
        value.Extras is null && audio is null ? value : value with { Extras = (value.Extras ?? Defaults) with { Audio = audio } };

    // Audio commands take effect immediately without publishing unfinished layout,
    // message or timer changes. Keep the same optimistic revision check as Save.
    private Task SaveAudio(OlcRoomAudio audio)
    {
        if (!CanEdit || _saved is null || _saving || _latest is not null || !audio.IsValid()) return Task.CompletedTask;
        var request = WithAudio(_saved, audio);
        if (request.MessageUntil <= DateTimeOffset.UtcNow)
            request = request with { Message = null, MessageUntil = null };
        return Publish(request, audioOnly: true);
    }

    private async Task Save()
    {
        if (!CanSave) return;
        var request = _draft with
        {
            Message = HasMessage ? _draft.Message!.Trim() : null,
            MessageUntil = !HasMessage ? null : _duration switch
            {
                -1 => _draft.MessageUntil,
                0 => null,
                _ => DateTimeOffset.UtcNow.AddMinutes(_duration)
            }
        };

        await Publish(WithAudio(request, _saved?.Extras?.Audio), audioOnly: false);
    }

    private async Task Publish(OlcDisplaySettings request, bool audioOnly)
    {
        if (_session is null) return;
        var ct = _session.Token;
        _saving = true;
        _sent = false;
        _error = null;
        try
        {
            using var response = await Http.PutAsJsonAsync(Endpoint, request, ct);
            if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.Conflict)
            {
                if (!ct.IsCancellationRequested) _error = response.StatusCode == HttpStatusCode.BadRequest &&
                    request.Extras?.TimerAction is "pause" or "resume"
                    ? "Uret har ændret sig. Vælg Fortryd, og tjek om tiden er gået."
                    : Failure(response.StatusCode);
                return;
            }
            var result = await ReadSettings(response, ct);
            if (ct.IsCancellationRequested) return;
            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                _latest = result;
                return;
            }
            var preserveDraft = audioOnly && Dirty;
            _saved = result;
            if (preserveDraft)
                Change(WithAudio(_draft with { Revision = result.Revision }, result.Extras?.Audio));
            else Undo();
            _sent = !audioOnly;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            if (!ct.IsCancellationRequested) _error = "Vi kunne ikke bekræfte ændringen. Din kladde er bevaret. Prøv igen.";
        }
        finally { if (!ct.IsCancellationRequested) _saving = false; }
    }

    private static async Task<OlcDisplaySettings> ReadSettings(HttpResponseMessage response, CancellationToken ct) =>
        await response.Content.ReadFromJsonAsync<OlcDisplaySettings>(ct) ?? throw new JsonException();

    private static string Failure(HttpStatusCode code) => code switch
    {
        HttpStatusCode.Unauthorized => "Din session er udløbet. Log ind igen.",
        HttpStatusCode.Forbidden => "Kun undervisere og administratorer kan styre skærmene.",
        HttpStatusCode.BadRequest => "Tjek layoutet, beskeden og varigheden, før du prøver igen.",
        _ => "Ingen forbindelse til skærmindstillingerne. Prøv igen."
    };

    public void Dispose()
    {
        _disposed = true;
        Auth.AuthStateChanged -= AccountChanged;
        ViewAs.Changed -= AccountChanged;
        _session?.Cancel();
        _session?.Dispose();
    }
}
