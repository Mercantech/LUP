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
    private Dictionary<string, DailyRouteOption> _catalog = [];
    private List<string>? _practice;
    private IReadOnlyList<string> _practicePath = [];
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
    private ElementReference _confirmButton;
    private bool _focusConfirm;

    private IReadOnlyList<string> Trail => _practice is not null ? _practicePath : _round?.RoutePath ?? [];
    private IReadOnlyList<string> RevealedCodes => _practice is not null ? _practice :
        _round?.RevealedCodes ?? [_day!.Route!.StartCode, _day.Route.GoalCode];
    private bool Arrived => _practice is not null ? _practicePath.Count > 0 : _round?.Status == DailyGameStatus.Won;
    private int? ExtraGuesses => _practice is not null ?
        DailyRouteConnections.CountExtra(_practice, _practicePath) : _round?.ExtraGuesses;
    private bool CanPlay => Auth.IsAuthenticated && !_loginRequired;
    private bool CanMove => CanPlay && (_practice is not null || _round?.Status == DailyGameStatus.Playing) && !Arrived;
    private string Name(string code) => _catalog.TryGetValue(code, out var option) ? option.Name :
        _countries.TryGetValue(code, out var country) ? country.Name : code;
    private static string CountLabel(int count) => $"{count.ToString("N0", Danish)} grænsekryds";

    protected override async Task OnInitializedAsync()
    {
        _subject = Auth.Subject;
        Auth.AuthStateChanged += OnAuthChanged;
        await LoadAsync();
        if (!_disposed) _ = WatchDayAsync(_lifetime.Token);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_focusConfirm)
        {
            _focusConfirm = false;
            if (_selected is not null && CanMove) await _confirmButton.FocusAsync(preventScroll: true);
        }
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
                else if (ReadDraft(DailyGameIds.Route) is { } selected && _catalog.ContainsKey(selected))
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
        _catalog = day?.Route?.Catalog?.ToDictionary(country => country.Code) ?? [];
        _practice = null;
        _practicePath = [];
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

    private void Choose(string? code)
    {
        if (!CanMove || _submitting || (code is not null && !_catalog.ContainsKey(code))) return;
        if (_selected != code) _pending = null;
        _selected = code;
        _notice = null;
        if (_practice is null) WriteDraft(DailyGameIds.Route, code);
    }

    private void FocusConfirm() => _focusConfirm = true;

    private async Task TravelAsync()
    {
        if (!CanMove || _submitting || _selected is not { } target || !_catalog.ContainsKey(target) ||
            _round is not { } round || Auth.Subject is not { } subject) return;
        if (RevealedCodes.Contains(target))
        {
            _notice = $"{Name(target)} er allerede på kortet.";
            _selected = null;
            if (_practice is null) WriteDraft(DailyGameIds.Route, null);
            _focusHeading = true;
            return;
        }
        if (_practice is not null)
        {
            _practice.Add(target);
            _practicePath = DailyRouteConnections.FindPath(round.Day.Route!, _practice);
            WriteDraft(PracticeSlot, "c/" + string.Join(',', _practice.Skip(2)));
            _selected = null;
            _notice = null;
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
                "unknown_country" => "Landet findes ikke i kataloget. Vælg et land igen.",
                null => null,
                _ => "Dit gæt kunne ikke gemmes. Vælg et land igen."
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
            else _notice = "Dit gæt kunne ikke bekræftes. Prøv igen med samme land.";
        }
        finally
        {
            if (IsCurrent(generation, subject)) _submitting = false;
        }
    }

    private void StartPractice()
    {
        if (_round?.Status != DailyGameStatus.Won || _day?.Route is not { } puzzle) return;
        _practice = [puzzle.StartCode, puzzle.GoalCode];
        _practicePath = [];
        _selected = _notice = null;
        WriteDraft(PracticeSlot, "c/");
        _focusHeading = true;
    }

    private void EndPractice()
    {
        _practice = null;
        _practicePath = [];
        _selected = _notice = null;
        WriteDraft(PracticeSlot, null);
        _focusHeading = true;
    }

    private void RestorePractice()
    {
        if (_day?.Route is not { } puzzle || ReadDraft(PracticeSlot) is not { } saved) return;
        // Earlier drafts contain either ordered guesses ("g/") or the old path starting at the origin.
        var hasPrefix = saved.StartsWith("c/", StringComparison.Ordinal) || saved.StartsWith("g/", StringComparison.Ordinal);
        var codes = (hasPrefix ? saved[2..] : saved).Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (!hasPrefix && codes.FirstOrDefault() != puzzle.StartCode) return;
        _practice = new[] { puzzle.StartCode, puzzle.GoalCode }.Concat(codes.Where(_catalog.ContainsKey)).Distinct().ToList();
        _practicePath = DailyRouteConnections.FindPath(puzzle, _practice);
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
