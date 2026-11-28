using System.Globalization;
using System.Net;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Games;
using Microsoft.AspNetCore.Components;

namespace Mercantec.Tech.Web.Pages;

public partial class DailyRoute
{
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private const string PracticeSlot = DailyGameIds.Route + ".practice";
    private readonly CancellationTokenSource _lifetime = new();
    private DailyGameDay? _day;
    private DailyGameRound? _round;
    private Dictionary<string, DailyRouteCountry> _countries = [];
    private List<string>? _practice;
    private DailyGameMove? _pending;
    private string? _selected;
    private string? _notice;
    private string? _subject;
    private int _generation;
    private bool _loginRequired;
    private bool _submitting;
    private bool _disposed;
    private bool _focusHeading;
    private ElementReference _controlHeading;

    private IReadOnlyList<string> Trail => (IReadOnlyList<string>?)_practice ??
        (_round?.RoutePath is { Count: > 0 } path ? path : [_day!.Route!.StartCode]);
    private bool Arrived => Trail[^1] == _day!.Route!.GoalCode;
    private bool CanPlay => Auth.IsAuthenticated && !_loginRequired;
    private bool CanMove => CanPlay && (_practice is not null || _round?.Status == DailyGameStatus.Playing) && !Arrived;
    private string Name(string code) => _countries.TryGetValue(code, out var country) ? country.Name : code;
    private static string CountLabel(int count) => $"{count.ToString("N0", Danish)} grænsekryds";

    private IEnumerable<DailyRouteCountry> Neighbours(string code) => _countries[code].Borders
        .Select(neighbour => _countries[neighbour]).OrderBy(country => country.Name, StringComparer.Create(Danish, true));

    protected override async Task OnInitializedAsync()
    {
        _subject = Auth.Subject;
        Auth.AuthStateChanged += OnAuthChanged;
        await LoadAsync();
        if (!_disposed) _ = WatchDayAsync(_lifetime.Token);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_focusHeading) return;
        _focusHeading = false;
        if (_round is not null) await _controlHeading.FocusAsync(preventScroll: true);
    }

    private async Task LoadAsync()
    {
        var generation = ++_generation;
        var subject = Auth.Subject;
        var ct = _lifetime.Token;
        _notice = null;
        try
        {
            var round = CanPlay ? await Games.GetRoundAsync(DailyGameIds.Route, ct) : null;
            var day = round?.Day ?? await Games.GetDayAsync(DailyGameIds.Route, ct);
            if (!IsCurrent(generation, subject)) return;
            SetState(day, round);
            if (_round is not null && subject is not null)
            {
                if (_round.Status == DailyGameStatus.Won)
                    RestorePractice();
                else if (ReadDraft(DailyGameIds.Route) is { } selected && IsBorder(selected))
                    _selected = selected;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            if (!IsCurrent(generation, subject)) return;
            if (CanPlay && ex is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized })
            {
                _loginRequired = true;
                SetState(_day, null);
                await LoadAsync();
            }
            else _notice = "Dagens rute kunne ikke hentes. Prøv igen.";
        }
    }

    private void SetState(DailyGameDay? day, DailyGameRound? round)
    {
        _day = day;
        _round = round;
        _countries = day?.Route?.Countries.ToDictionary(country => country.Code) ?? [];
        _practice = null;
        _pending = null;
        _selected = null;
    }

    private bool IsCurrent(int generation, string? subject) =>
        !_disposed && generation == _generation && subject == Auth.Subject;

    private void OnAuthChanged()
    {
        if (_disposed || _subject == Auth.Subject) return;
        _subject = Auth.Subject;
        _ = InvokeAsync(async () =>
        {
            if (_disposed) return;
            SetState(_day, null);
            _submitting = false;
            _loginRequired = false;
            _focusHeading = false;
            StateHasChanged();
            await LoadAsync();
            if (!_disposed) StateHasChanged();
        });
    }

    private async Task WatchDayAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var remaining = _day?.NextRoundAt - DateTimeOffset.UtcNow;
                await Task.Delay(remaining is { TotalSeconds: > 0 and < 60 }
                    ? remaining.Value + TimeSpan.FromMilliseconds(250) : TimeSpan.FromMinutes(1), ct);
                await InvokeAsync(async () =>
                {
                    if (_disposed || _submitting || _day is null || _day.NextRoundAt > DateTimeOffset.UtcNow) return;
                    SetState(null, null);
                    StateHasChanged();
                    await LoadAsync();
                    if (!_disposed) StateHasChanged();
                });
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private bool IsBorder(string code) => _countries[Trail[^1]].Borders.Contains(code);

    private void Choose(string code)
    {
        if (!CanMove || _submitting || !IsBorder(code)) return;
        if (_selected != code) _pending = null;
        _selected = code;
        _notice = null;
        if (_practice is null) WriteDraft(DailyGameIds.Route, code);
    }

    private async Task TravelAsync()
    {
        if (!CanMove || _submitting || _selected is not { } target || !IsBorder(target) ||
            _round is not { } round || Auth.Subject is not { } subject) return;
        if (_practice is not null)
        {
            _practice.Add(target);
            WriteDraft(PracticeSlot, string.Join(',', _practice));
            _selected = null;
            _focusHeading = true;
            return;
        }

        var generation = _generation;
        var ct = _lifetime.Token;
        _pending ??= new DailyGameMove(round.Day.Date, round.Version, Guid.NewGuid(), CountryCode: target);
        _submitting = true;
        _notice = null;
        try
        {
            var result = await Games.MoveAsync(DailyGameIds.Route, "travel", _pending, subject, ct);
            if (!IsCurrent(generation, subject)) return;
            SetState(result.Day, result);
            WriteDraft(DailyGameIds.Route, null);
            _focusHeading = true;
            _notice = result.Error switch
            {
                "round_changed" => "Din rute blev opdateret fra en anden fane eller enhed.",
                "day_changed" => "En ny dag er begyndt. Her er dagens rute.",
                "invalid_border" => "Landene deler ingen spilbar grænse. Vælg et andet naboland.",
                null => null,
                _ => "Grænsekrydset kunne ikke gemmes. Vælg et naboland igen."
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            if (!IsCurrent(generation, subject)) return;
            if (ex is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized })
            {
                _loginRequired = true;
                SetState(_day, null);
            }
            else _notice = "Grænsekrydset kunne ikke bekræftes. Prøv igen med samme land.";
        }
        finally
        {
            if (IsCurrent(generation, subject)) _submitting = false;
        }
    }

    private void StartPractice()
    {
        if (_round?.Status != DailyGameStatus.Won || _day?.Route is not { } puzzle) return;
        _practice = [puzzle.StartCode];
        _selected = _notice = null;
        WriteDraft(PracticeSlot, puzzle.StartCode);
        _focusHeading = true;
    }

    private void EndPractice()
    {
        _practice = null;
        _selected = _notice = null;
        WriteDraft(PracticeSlot, null);
        _focusHeading = true;
    }

    private void RestorePractice()
    {
        if (_day?.Route is not { } puzzle || ReadDraft(PracticeSlot) is not { } saved) return;
        var path = saved.Split(',');
        if (path[0] != puzzle.StartCode) return;
        for (var i = 1; i < path.Length; i++)
        {
            if (path[i - 1] == puzzle.GoalCode || !_countries[path[i - 1]].Borders.Contains(path[i])) return;
        }
        _practice = [..path];
    }

    private string? ReadDraft(string slot) => _round is { } round && Auth.Subject is { } subject
        ? DailyGameDraft.Read(JS, slot, subject, round.Day.Date, round.Version) : null;

    private void WriteDraft(string slot, string? value)
    {
        if (_round is { } round && Auth.Subject is { } subject)
            DailyGameDraft.Write(JS, slot, subject, round.Day.Date, round.Version, value);
    }

    public void Dispose()
    {
        _disposed = true;
        Auth.AuthStateChanged -= OnAuthChanged;
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
