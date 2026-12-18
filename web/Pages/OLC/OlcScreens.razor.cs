using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.Learning;
using Mercantec.Tech.Web.Theming;
using Microsoft.AspNetCore.Components;

namespace Mercantec.Tech.Web.Pages.OLC;

public partial class OlcScreens : IDisposable
{
    [Parameter, EditorRequired] public OlcDisplaySettings Published { get; set; } = OlcDisplaySettings.Default;
    [Parameter] public bool AudioDisabled { get; set; }
    [Parameter] public EventCallback<OlcRoomAudio> AudioChanged { get; set; }
    [Parameter] public EventCallback<int?> OnlineCountChanged { get; set; }
    [Parameter, EditorRequired] public CancellationToken SessionToken { get; set; }
    [Inject] private HttpClient Http { get; set; } = default!;
    [Inject] private AuthRedirect Redirect { get; set; } = default!;

    private const string Endpoint = "olc/control/screens";
    private CancellationTokenSource _stop = default!;
    private OlcScreen[] _screens = [];
    private bool _fetching, _saving, _loaded;
    private int _writes;
    private int? _onlineCount;
    private Guid? _editing;
    private string _name = "";
    private string? _statusError, _saveError;
    private bool Connected => _loaded && _statusError is null;
    private bool ValidName => !string.IsNullOrWhiteSpace(_name) && _name.Length <= 48 &&
        !_name.Any(c => char.IsControl(c) || c is '<' or '>');

    protected override async Task OnInitializedAsync()
    {
        _stop = CancellationTokenSource.CreateLinkedTokenSource(SessionToken);
        var ct = _stop.Token;
        if (!Redirect.ShowsTeacherChrome || ct.IsCancellationRequested) return;
        await Refresh();
        if (!ct.IsCancellationRequested) _ = Poll(ct);
    }

    private async Task Poll(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (!Redirect.ShowsTeacherChrome) return;
                await Refresh();
                if (!ct.IsCancellationRequested) StateHasChanged();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private async Task Refresh()
    {
        if (_fetching || _saving || _stop.IsCancellationRequested || !Redirect.ShowsTeacherChrome) return;
        var ct = _stop.Token;
        var writes = _writes;
        _fetching = true;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            var screens = await Http.GetFromJsonAsync<OlcScreen[]>(Endpoint, timeout.Token) ?? throw new JsonException();
            // A GET started before a rename must never put the old name back.
            if (ct.IsCancellationRequested || writes != _writes) return;
            _screens = screens;
            _loaded = true;
            _statusError = null;
            if (_editing is { } id && !_screens.Any(s => s.Id == id)) CancelEdit();
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            if (ct.IsCancellationRequested || writes != _writes) return;
            if (ex is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden })
            {
                _screens = [];
                CancelEdit();
                _statusError = "Du har ikke adgang til skærmlisten.";
            }
            else _statusError = _screens.Length == 0 ? "Kan ikke hente skærme. Vi prøver igen automatisk."
                : "Ingen forbindelse. Her er de senest kendte oplysninger.";
        }
        finally { _fetching = false; }
        await ReportOnlineCount();
    }

    private Task ReportOnlineCount()
    {
        int? count = Connected ? _screens.Count(s => s.Online) : null;
        if (count == _onlineCount || _stop.IsCancellationRequested) return Task.CompletedTask;
        _onlineCount = count;
        return OnlineCountChanged.InvokeAsync(count);
    }

    private void Edit(OlcScreen screen)
    {
        _editing = screen.Id;
        _name = screen.Name;
        _saveError = null;
    }

    private void CancelEdit()
    {
        _editing = null;
        _name = "";
        _saveError = null;
    }

    private async Task Rename()
    {
        if (_editing is not { } id || !ValidName || _saving || _stop.IsCancellationRequested || !Redirect.ShowsTeacherChrome) return;
        var ct = _stop.Token;
        _saving = true;
        _saveError = null;
        _writes++;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            using var response = await Http.PutAsJsonAsync($"{Endpoint}/{id:D}", new OlcScreenName(_name.Trim()), timeout.Token);
            response.EnsureSuccessStatusCode();
            var updated = await response.Content.ReadFromJsonAsync<OlcScreen>(timeout.Token);
            if (updated?.Id != id) throw new JsonException();
            if (ct.IsCancellationRequested) return;
            _screens = _screens.Select(s => s.Id == id ? updated : s).ToArray();
            CancelEdit();
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            if (!ct.IsCancellationRequested)
                _saveError = ex is HttpRequestException { StatusCode: HttpStatusCode.NotFound }
                    ? "Skærmen er ikke længere registreret." : "Navnet kunne ikke gemmes. Prøv igen.";
        }
        finally { _saving = false; }
        await ReportOnlineCount();
    }

    private static string LastSeen(DateTimeOffset value)
    {
        var time = HoldTime.Local(value);
        return time.ToString(time.Date == HoldTime.Local(DateTimeOffset.UtcNow).Date ? "HH.mm.ss" : "dd.MM HH.mm");
    }

    private static string ThemeName(OlcScreen screen) =>
        ThemeCatalog.All.FirstOrDefault(t => t.Id == screen.Theme)?.Name ?? "Ukendt tema";
    private static string ThemeIcon(OlcScreen screen) =>
        ThemeCatalog.All.FirstOrDefault(t => t.Id == screen.Theme)?.Icon ?? "screen";

    private bool DifferentTheme(OlcScreen screen)
    {
        var expected = Published.Theme switch
        {
            "local" => null,
            "month" => HoldTime.Local(DateTimeOffset.UtcNow).Month switch
            {
                1 => "newyear", 2 => "valentine", 4 => "easter", 12 => "christmas", _ => null
            },
            _ => Published.Theme
        };
        return expected is not null && expected != screen.Theme;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }
}
