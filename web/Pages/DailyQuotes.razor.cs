using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;
using Microsoft.AspNetCore.Components;

namespace Mercantec.Tech.Web.Pages;

public partial class DailyQuotes : IDisposable
{
    [Inject] private AuthService Auth { get; set; } = default!;
    [Inject] private AuthRedirect Redirect { get; set; } = default!;
    [Inject] private ViewAsStudentContext ViewAs { get; set; } = default!;
    [Inject] private HttpClient Http { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;
    [SupplyParameterFromQuery(Name = "vis")] public string? View { get; set; }

    private const string Endpoint = "daily-quotes";
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private static readonly (string Key, string Label)[] Tabs =
        [("forslag", "Forslag"), ("pulje", "Pulje"), ("plan", "Valgte"), ("historik", "Historik")];
    private enum ActionKind { Select, Clear, Delete, Approve, Pause, Resume }
    private sealed record Decision(Guid Id, ActionKind Kind);

    private DailyQuoteBoard? _board;
    private CancellationTokenSource? _session;
    private (string? Subject, bool SignedIn, bool Teacher, bool Preview) _account;
    private Decision? _action;
    private string? _loadError, _formError, _actionError, _notice, _lastView;
    private string _text = "", _source = "", _search = "";
    private DateOnly? _day;
    private bool _busy, _saving, _disposed;

    private bool Teacher => _board?.CanChoose == true && Redirect.ShowsTeacherChrome;
    private string Tab => View is "pulje" or "plan" or "historik" ? View : "forslag";
    private string Href(string key) => Nav.GetUriWithQueryParameter("vis", key == "forslag" ? null : key);
    private static bool Pending(DailyQuoteEntry item) => !item.Dismissed && item.Day is null && item.InPool is null;
    private int ActiveCount => _board!.Entries.Count(x => x.InPool == true);
    private bool AtLimit => !Teacher && _board?.Entries.Count(x => x.Mine && Pending(x)) >= DailyQuoteInput.MaxPending;
    private bool CanSubmit => !_saving && !_busy && !AtLimit && !string.IsNullOrWhiteSpace(_text) && !ViewAs.IsActive;
    private bool ValidDay => _day >= _board!.Today && _day <= _board.Today.AddDays(DailyQuoteInput.MaxDaysAhead);
    private DailyQuoteEntry? Occupied => _day.HasValue ? _board!.Entries.FirstOrDefault(x => x.Day == _day) : null;

    private DailyQuoteEntry[] Entries
    {
        get
        {
            var entries = _board!.Entries;
            if (!Teacher) return entries.Where(x => x.Mine).ToArray();
            var search = _search.Trim();
            return Tab switch
            {
                "pulje" => entries.Where(x => x.InPool.HasValue && !x.Dismissed &&
                    (x.Text.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                     x.Source?.Contains(search, StringComparison.OrdinalIgnoreCase) == true)).ToArray(),
                "plan" => entries.Where(x => x.Day >= _board.Today).OrderBy(x => x.Day).ToArray(),
                "historik" => entries.Where(x => x.Dismissed || x.Day < _board.Today).ToArray(),
                _ => entries.Where(Pending).ToArray()
            };
        }
    }

    private string EmptyText => !Teacher ? "Når du sender et forslag, kan du følge det her." : Tab switch
    {
        "pulje" when !string.IsNullOrWhiteSpace(_search) => "Ingen citater matcher din søgning.",
        "pulje" => "Godkend et forslag for at lægge det i puljen.",
        "plan" => "Ingen manuelle valg. På dage uden et valg bruger LUP de aktive citater i puljen.",
        "historik" => "Her kommer tidligere citater og afviste forslag.",
        _ => "Ingen forslag venter. Du kan også selv sende et forslag."
    };

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static bool HasReference(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    private string Status(DailyQuoteEntry item)
    {
        if (item.Dismissed) return Teacher ? "Afvist" : "Ikke valgt";
        if (item.Day is not { } day) return "Afventer svar";
        if (day == _board!.Today) return "Valgt til i dag";
        return (day < _board.Today ? "Vist " : "Valgt til ") + day.ToString("d. MMM yyyy", Danish);
    }

    private string ConfirmText(ActionKind kind, DailyQuoteEntry item) => kind switch
    {
        ActionKind.Approve or ActionKind.Resume => "Teksten og kilden kan automatisk vises i LUP og på OLC-skærmen på dage uden et manuelt valg.",
        ActionKind.Pause when item.Id == _board!.AutomaticId => "Dagens citat forsvinder. LUP vælger et andet, hvis der er flere aktive citater.",
        ActionKind.Pause when item.Day >= _board!.Today => "Det manuelle valg bliver stående. LUP springer citatet over ved automatisk valg.",
        ActionKind.Pause => "LUP springer citatet over, indtil du aktiverer det igen.",
        ActionKind.Clear => "Fjern det manuelle valg? LUP bruger puljen på den dato, hvis der er aktive citater.",
        _ => Teacher ? "Afvis forslaget? Afsenderen kan se, at det ikke blev valgt." : "Vil du trække forslaget tilbage? Det bliver slettet."
    };

    private string ConfirmLabel(ActionKind kind) => kind switch
    {
        ActionKind.Select when Occupied is not null => "Erstat citat",
        ActionKind.Select when _day == _board!.Today => "Vælg til i dag",
        ActionKind.Select => "Vælg til datoen",
        ActionKind.Clear => "Fjern valg",
        ActionKind.Approve => "Godkend til puljen",
        ActionKind.Pause => "Sæt på pause",
        ActionKind.Resume => "Aktivér",
        _ => Teacher ? "Afvis forslag" : "Træk tilbage"
    };

    protected override Task OnInitializedAsync()
    {
        Auth.AuthStateChanged += AccountChanged;
        ViewAs.Changed += AccountChanged;
        return ChangeAccount();
    }

    protected override void OnParametersSet()
    {
        if (_lastView != View) CloseAction();
        _lastView = View;
    }

    private void AccountChanged() => _ = InvokeAsync(async () =>
    {
        if (_disposed) return;
        var task = ChangeAccount();
        StateHasChanged();
        await task;
        if (!_disposed) StateHasChanged();
    });

    private Task ChangeAccount()
    {
        var account = (Auth.Subject, Auth.IsAuthenticated, Redirect.ShowsTeacherChrome, ViewAs.IsActive);
        if (_session is not null && _account == account) return Task.CompletedTask;
        _account = account;
        StopSession();
        _board = null;
        _text = _source = _search = "";
        _loadError = _formError = _actionError = _notice = null;
        _busy = _saving = false;
        CloseAction();
        if (!Auth.IsInitialized || !Auth.IsAuthenticated) return Task.CompletedTask;
        _session = new();
        _ = Poll(_session.Token);
        return Refresh();
    }

    private async Task Poll(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(45));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (_busy || _action is not null || _board is null) continue;
                await Refresh();
                if (!ct.IsCancellationRequested) await InvokeAsync(StateHasChanged);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private Task Refresh() => Send(new(HttpMethod.Get, Endpoint));

    private void Open(DailyQuoteEntry item, ActionKind kind)
    {
        _notice = _actionError = null;
        _action = new(item.Id, kind);
        _day = _board!.Today;
    }

    private void CloseAction()
    {
        _action = null;
        _day = null;
    }

    private async Task Submit()
    {
        if (!CanSubmit) return;
        var source = string.IsNullOrWhiteSpace(_source) ? null : _source.Trim();
        var singleLine = string.Join(' ', _text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var input = new DailyQuoteInput(singleLine, source);
        if (!await Send(new(HttpMethod.Post, Endpoint) { Content = JsonContent.Create(input) })) return;
        _text = _source = "";
        _notice = Teacher ? "Forslaget er sendt. Vælg en dato eller godkend det til puljen." : "Dit forslag er sendt til underviserne.";
        if (Teacher && Tab != "forslag") Nav.NavigateTo(Href("forslag"), replace: true);
    }

    private async Task Confirm()
    {
        if (_action is not { } action || _busy || ViewAs.IsActive) return;
        var path = $"{Endpoint}/{action.Id}";
        HttpRequestMessage request;
        string notice;
        if (action.Kind == ActionKind.Select)
        {
            if (!Teacher || !ValidDay || _day is not { } day) return;
            request = new(HttpMethod.Put, path + "/select") { Content = JsonContent.Create(new DailyQuoteSelection(day, Occupied?.Id)) };
            notice = day == _board!.Today ? "Dagens citat er valgt." : $"Citatet er valgt til {day.ToString("d. MMMM", Danish)}.";
        }
        else if (action.Kind is ActionKind.Approve or ActionKind.Pause or ActionKind.Resume)
        {
            if (!Teacher) return;
            var approval = new DailyQuoteApproval(action.Kind != ActionKind.Pause);
            request = new(HttpMethod.Put, path + "/pool") { Content = JsonContent.Create(approval) };
            notice = action.Kind switch
            {
                ActionKind.Approve => "Forslaget er godkendt til puljen.",
                ActionKind.Pause => "Citatet er sat på pause.",
                _ => "Citatet er aktivt i puljen igen."
            };
        }
        else
        {
            bool clear = action.Kind == ActionKind.Clear;
            request = new(HttpMethod.Delete, clear ? path + "/selection" : path);
            notice = clear ? "Det manuelle valg er fjernet." : Teacher ? "Forslaget er afvist." : "Dit forslag er trukket tilbage.";
        }

        if (await Send(request)) _notice = notice;
    }

    private async Task<bool> Send(HttpRequestMessage request)
    {
        using var message = request;
        if (_session is null || _busy || _disposed) return false;
        var ct = _session.Token;
        bool read = message.Method == HttpMethod.Get, submit = message.Method == HttpMethod.Post;
        _busy = true;
        _saving = !read;
        if (!read) _notice = _formError = _actionError = null;
        var error = read ? "Kunne ikke hente citaterne." : "Ændringen kunne ikke gemmes. Prøv igen.";
        bool conflict = false;
        try
        {
            using var response = await Http.SendAsync(message, ct);
            if (response.IsSuccessStatusCode)
            {
                var value = await response.Content.ReadFromJsonAsync<DailyQuoteBoard>(ct);
                if (value is not null && !ct.IsCancellationRequested)
                {
                    _board = value;
                    _loadError = null;
                    if (!read) CloseAction();
                    return true;
                }
            }
            else
            {
                conflict = !read && !submit && response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound;
                if (response.StatusCode == HttpStatusCode.Unauthorized) error = "Log ind igen for at se citaterne.";
                else if (response.StatusCode == HttpStatusCode.Forbidden) error = "Du har ikke adgang til handlingen.";
                else if ((int)response.StatusCode < 500)
                {
                    var detail = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
                    if (detail.ValueKind == JsonValueKind.Object && detail.TryGetProperty("error", out var value) &&
                        value.ValueKind == JsonValueKind.String) error = value.GetString() ?? error;
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException) { }
        finally
        {
            if (!ct.IsCancellationRequested) _busy = _saving = false;
        }

        if (ct.IsCancellationRequested) return false;
        if (read) _loadError = error;
        else if (submit) _formError = error;
        else _actionError = error;
        if (conflict)
        {
            CloseAction();
            if (await Send(new(HttpMethod.Get, Endpoint)))
                _actionError = "Forslagene er ændret af en anden. Listen er opdateret. Vælg igen.";
        }
        return false;
    }

    private void StopSession()
    {
        _session?.Cancel();
        _session?.Dispose();
        _session = null;
    }

    public void Dispose()
    {
        _disposed = true;
        Auth.AuthStateChanged -= AccountChanged;
        ViewAs.Changed -= AccountChanged;
        StopSession();
    }
}
