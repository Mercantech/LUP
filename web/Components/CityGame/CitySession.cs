using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts.City;

namespace Mercantec.Tech.Web.Components.CityGame;

internal static class CityFormat
{
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    public static string Number(long value) => value.ToString("N0", Danish);
    public static string ShortNumber(long value) => value switch
    {
        >= 1_000_000_000 => (value / 1_000_000_000m).ToString("0.##", Danish) + " mia.",
        >= 1_000_000 => (value / 1_000_000m).ToString("0.##", Danish) + " mio.",
        _ => Number(value)
    };
    public static string UnitPrice(long price, int quantity) => ((decimal)price / quantity).ToString("0.####", Danish);
    public static string Duration(long ticks)
    {
        var time = TimeSpan.FromTicks(Math.Max(0, ticks));
        return time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes:00}:{time.Seconds:00}";
    }
    public const int LevelsPerStage = 5;

    public static string Art(int id, int level = 1, bool working = false, bool still = false)
    {
        int stage = level / LevelsPerStage * LevelsPerStage;
        var fragment = stage > 0 ? $"#{(working ? "work" : "lv")}{stage}" : working ? "#active" : "";
        return $"/images/city/{id}.svg{(still ? "?v=static" : "")}{fragment}";
    }

    public static string Cell(int x, int y, int width = 1, int height = 1) =>
        $"grid-area:{y + 1}/{x + 1}/span {height}/span {width};--depth:{y + height}";

    public static string TileImage(string kind) => $"/images/city/{(kind == "flower" ? "flowers" : kind)}.svg";
    public static string ItemName(int id) => CityCatalog.Buildings[id].Item;
    public static string DistrictName(int id) => CityCatalog.Districts[id].Name;
    public static string BuildingName(int id) => CityCatalog.Buildings[id].Name;
    public static string TileName(string kind) => kind switch
    {
        "road" => "Vej", "tree" => "Træ", "flower" => "Blomster", "fountain" => "Springvand",
        "remove" => "Fjern", "move" => "Flyt", _ => ""
    };
}

// One instance per open game. All writes are server commands. The local snapshot is only for display.
public sealed class CitySession(HttpClient http, Guid owner, CancellationToken lifetime)
{
    public CityView? View { get; private set; }
    public CityState State { get; private set; } = null!;
    public DateTimeOffset Now { get; private set; }
    public bool Busy { get; private set; }
    public string? Error { get; private set; }
    public string? Notice { get; set; }
    public event Action? Changed;
    private long _origin;
    private long _noticeTime;
    private Guid _opening = Guid.NewGuid();
    private bool _refreshing;

    public void Dismiss() { Error = null; Notice = null; }
    public void Notify(string message)
    {
        Notice = message;
        _noticeTime = Environment.TickCount64;
        Changed?.Invoke();
    }

    public void Tick()
    {
        if (View is null) return;
        Now = View.ServerTime.AddMilliseconds(Environment.TickCount64 - _origin);
        CityRules.Advance(State, Now);
        if (Notice is not null && Environment.TickCount64 - _noticeTime > 6000) Notice = null;
    }

    private void Load(CityView view)
    {
        if (view.Subject != owner) throw new InvalidOperationException("Kontoen er skiftet. Åbn byen igen.");
        View = view;
        _origin = Environment.TickCount64;
        State = view.State.Copy();
        Now = view.ServerTime;
    }

    public async Task<T?> Read<T>(string path, CancellationToken cancel = default) where T : class
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime, cancel);
        try
        {
            using var response = await http.GetAsync("city/" + path, request.Token);
            if (response.IsSuccessStatusCode)
                return await response.Content.ReadFromJsonAsync<T>(request.Token);
            Error = await ErrorMessage(response, request.Token);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { return null; }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            Error = "Kunne ikke hente data. Tjek forbindelsen og prøv igen.";
        }
        Changed?.Invoke();
        return null;
    }

    public async Task Sync()
    {
        if (Busy || _refreshing || View is null) return;
        _refreshing = true;
        try
        {
            var start = View;
            if (await Read<CityView>("me") is { } updated && !Busy && ReferenceEquals(start, View) && updated.Subject == owner)
                Load(updated);
        }
        finally { _refreshing = false; }
    }

    public async Task<bool> Open()
    {
        if (!await Send("open", new CityOpenRequest(_opening, owner))) return false;
        _opening = Guid.NewGuid();
        return true;
    }
    public Task<bool> Act(CityAction action, long? expectedCost = null) =>
        Send("action", new CityActionRequest(Guid.NewGuid(), owner, View!.State.Revision, action, expectedCost));
    public Task<bool> Settings(bool showCard, bool ranked) =>
        Send("settings", new CitySettingsRequest(Guid.NewGuid(), owner, View!.State.Revision, showCard, ranked));
    public Task<bool> Social(string kind, Guid cityId, int id = 0) =>
        Send("social", new CitySocialRequest(Guid.NewGuid(), owner, View!.State.Revision, kind, cityId, id));
    public Task<bool> Trade(string kind, int itemId = 0, int quantity = 0, long price = 0, Guid listingId = default) =>
        Send("market", new CityMarketRequest(Guid.NewGuid(), owner, View!.State.Revision, kind, itemId, quantity, price, listingId));

    private async Task<bool> Send<T>(string path, T command)
    {
        if (Busy || lifetime.IsCancellationRequested) return false;
        Busy = true;
        Dismiss();
        Changed?.Invoke();
        try
        {
            using var response = await http.PostAsJsonAsync("city/" + path, command, lifetime);
            if (!response.IsSuccessStatusCode)
            {
                Error = await ErrorMessage(response, lifetime);
                if (response.StatusCode == HttpStatusCode.Conflict && await Read<CityView>("me") is { } fresh)
                    Load(fresh);
                return false;
            }
            var view = await response.Content.ReadFromJsonAsync<CityView>(lifetime);
            if (view is null) throw new JsonException();
            Load(view);
            return true;
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return false; }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException or InvalidOperationException)
        {
            Error = "Handlingen kunne ikke bekræftes. Opdatér byen, og kontrollér resultatet.";
            return false;
        }
        finally { Busy = false; Changed?.Invoke(); }
    }

    private static async Task<string> ErrorMessage(HttpResponseMessage response, CancellationToken token)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized) return "Log ind igen for at fortsætte.";
        try
        {
            if (await response.Content.ReadFromJsonAsync<CityError>(token) is { Message.Length: > 0 } error)
                return error.Message;
        }
        catch (JsonException) { }
        return "Byen kunne ikke opdateres. Prøv igen.";
    }
}
