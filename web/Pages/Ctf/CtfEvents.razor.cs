using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Components;

namespace Mercantec.Tech.Web.Pages.Ctf;

public partial class CtfEvents : IDisposable
{
    [Inject] private HttpClient Http { get; set; } = null!;
    [Inject] private NavigationManager Nav { get; set; } = null!;
    [Parameter] public bool IsTeacher { get; set; }
    [Parameter] public Guid? SelectedId { get; set; }
    [Parameter] public bool MyTeams { get; set; }

    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private const string BasePath = "/ctf/konkurrencer";
    private CtfEventIndex? index;
    private CtfEventDetail? detail;
    private CtfEventChallenge[] catalog = [];
    private CtfEventGroup[] groups = [];
    private readonly HashSet<Guid> selectedMembers = [], selectedVersions = [], release = [];
    private readonly CancellationTokenSource lifetime = new();
    private (Guid?, bool, bool)? route;
    private bool loading, busy, editing, importOpen;
    private string? error, notice;
    private string filter = "open", search = "", taskSearch = "", title = "", description = "", formation = "self";
    private string teamName = "", assignAlias = "", importName = "";
    private bool teamMode;
    private string TeamType
    {
        get => teamMode ? "teams" : "individual";
        set => teamMode = value == "teams";
    }
    private int minimum = 2, maximum = 4;
    private DateTime start, end;
    private TimeSpan drift;
    private Guid? importGroup, moveMember, destination, assignTeam;
    private CtfEventGroup? SelectedGroup => groups.FirstOrDefault(g => g.GroupId == importGroup);
    private DateTime Now => DateTime.UtcNow + drift;
    private bool CanManage => IsTeacher && detail?.Event.CanManage == true;
    private CtfEventRoster? Mine => detail?.Teams.FirstOrDefault(t => t.Id == detail.Event.MyTeamId);

    protected override void OnInitialized() => _ = TickAsync(lifetime.Token);

    protected override async Task OnParametersSetAsync()
    {
        if (route == (SelectedId, MyTeams, IsTeacher)) return;
        route = (SelectedId, MyTeams, IsTeacher);
        index = null;
        detail = null;
        notice = error = null;
        editing = importOpen = false;
        teamName = assignAlias = importName = search = "";
        importGroup = moveMember = destination = assignTeam = null;
        selectedMembers.Clear();
        release.Clear();
        filter = "open";
        busy = false;
        await ReloadAsync();
    }

    private async Task TickAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (editing || loading || busy) continue;
                await InvokeAsync(async () =>
                {
                    if (detail is not null && !CanManage && detail.Event.EndsAtUtc >= Now.AddSeconds(-15))
                    {
                        try { await ReadAsync(); }
                        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException
                            or OperationCanceledException) { /* Manual refresh keeps reporting meaningful errors. */ }
                    }
                    StateHasChanged();
                });
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private async Task ReadAsync()
    {
        var current = route;
        if (SelectedId is Guid id)
        {
            var snapshot = await Get<CtfEventDetail>($"/{id}");
            if (route != current) return;
            detail = snapshot;
            drift = snapshot.NowUtc - DateTime.UtcNow;
        }
        else
        {
            var snapshot = await Get<CtfEventIndex>("");
            if (route != current) return;
            index = snapshot;
            drift = snapshot.NowUtc - DateTime.UtcNow;
            if (filter == "open" && !All.Any(e => e.EndsAtUtc > Now)) filter = "all";
        }
    }

    private async Task ReloadAsync()
    {
        var current = route;
        loading = true;
        await Run(ReadAsync);
        if (route == current) loading = false;
    }

    private async Task Run(Func<Task> action)
    {
        if (busy) return;
        var current = route;
        busy = true;
        notice = error = null;
        try { await action(); }
        catch (InvalidOperationException ex) { if (current == route) error = ex.Message; }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            if (current == route) error = "LUP kunne ikke hente konkurrencen. Prøv igen.";
        }
        finally { if (current == route) busy = false; }
    }

    private async Task<T> Get<T>(string path)
    {
        using var response = await Http.GetAsync("ctf/events" + path, lifetime.Token);
        await Check(response);
        return (await response.Content.ReadFromJsonAsync<T>(cancellationToken: lifetime.Token))
            ?? throw new InvalidOperationException("LUP returnerede et tomt svar.");
    }

    private static async Task Check(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        try
        {
            using var json = await response.Content.ReadFromJsonAsync<JsonDocument>();
            if (json?.RootElement.ValueKind == JsonValueKind.Object &&
                json.RootElement.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String)
                throw new InvalidOperationException(message.GetString());
        }
        catch (JsonException) { }
        throw new InvalidOperationException(response.StatusCode switch
        {
            System.Net.HttpStatusCode.NotFound => "Konkurrencen eller teamet blev ikke fundet.",
            System.Net.HttpStatusCode.Forbidden => "Du har ikke adgang til at ændre konkurrencen.",
            System.Net.HttpStatusCode.Unauthorized => "Log ind igen for at fortsætte.",
            _ => "Handlingen mislykkedes. Tjek oplysningerne, og prøv igen."
        });
    }

    private Task Act(string operation, string message, object? body = null) => Run(async () =>
    {
        var current = route;
        using var response = await Http.PostAsync($"ctf/events/{SelectedId}/{operation}",
            body == null ? null : JsonContent.Create(body, body.GetType()), lifetime.Token);
        await Check(response);
        if (route != current) return;
        if (operation == "teams")
        {
            teamName = importName = "";
            importOpen = false;
            selectedMembers.Clear();
        }
        if (operation == "assign")
        {
            moveMember = destination = assignTeam = null;
            assignAlias = "";
        }
        if (operation == "release") release.Clear();
        notice = message;
        await ReadAsync();
    });

    private Task BeginEdit() => Run(async () =>
    {
        var current = route;
        var approved = await Get<CtfEventChallenge[]>("/catalog");
        if (current != route) return;
        var saved = detail?.Event;
        title = saved?.Title ?? "";
        description = saved?.Description ?? "";
        teamMode = saved?.TeamMode ?? false;
        formation = saved?.Formation ?? "self";
        minimum = teamMode ? saved!.MinTeamSize : 2;
        maximum = teamMode ? saved!.MaxTeamSize : 4;
        var local = Now.ToLocalTime();
        start = saved?.StartsAtUtc.ToLocalTime() ?? local.Date.AddHours(local.Hour + 1);
        end = saved?.EndsAtUtc.ToLocalTime() ?? start.AddHours(2);
        taskSearch = "";
        selectedVersions.Clear();
        var pinned = detail?.Challenges ?? [];
        selectedVersions.UnionWith(pinned.Select(v => v.VersionId));
        catalog = approved.Concat(pinned).DistinctBy(v => v.VersionId).OrderBy(v => v.Category)
            .ThenBy(v => v.Title).ThenByDescending(v => v.Number).ToArray();
        editing = true;
    });

    private void Pick(CtfEventChallenge version)
    {
        if (selectedVersions.Remove(version.VersionId)) return;
        foreach (var other in catalog.Where(x => x.ChallengeId == version.ChallengeId))
            selectedVersions.Remove(other.VersionId);
        selectedVersions.Add(version.VersionId);
    }

    private Task Save() => Run(async () =>
    {
        var current = route;
        if (end <= start || end.ToUniversalTime() <= Now)
            throw new InvalidOperationException("Vælg en sluttid efter start og senere end nu.");
        if (teamMode && (minimum < 1 || maximum > 100 || minimum > maximum))
            throw new InvalidOperationException("Vælg et minimum og maksimum mellem 1 og 100.");
        var request = new CtfEventSave(title, description, start.ToUniversalTime(), end.ToUniversalTime(),
            teamMode, formation, minimum, maximum, selectedVersions.ToArray(), detail?.Event.Version ?? 0);
        using var response = SelectedId is Guid id
            ? await Http.PutAsJsonAsync($"ctf/events/{id}", request, lifetime.Token)
            : await Http.PostAsJsonAsync("ctf/events", request, lifetime.Token);
        await Check(response);
        var savedId = await response.Content.ReadFromJsonAsync<Guid>(cancellationToken: lifetime.Token);
        if (route != current) return;
        editing = false;
        if (savedId != SelectedId) Nav.NavigateTo($"{BasePath}/{savedId}");
        else
        {
            notice = "Ændringerne er gemt.";
            await ReadAsync();
        }
    });

    private Task Import() => Run(async () =>
    {
        var current = route;
        var result = await Get<CtfEventGroup[]>($"/{SelectedId}/groups");
        if (route != current) return;
        groups = result;
        importOpen = true;
        SelectGroup(null);
    });

    private void SelectGroup(Guid? id)
    {
        importGroup = id;
        selectedMembers.Clear();
        importName = SelectedGroup?.Name ?? "";
        if (SelectedGroup is { } group)
            selectedMembers.UnionWith(group.Members.Where(m => m.Linked && !m.Assigned).Select(m => m.MembershipId));
    }

    private static void Toggle(HashSet<Guid> selection, Guid id)
    {
        if (!selection.Remove(id)) selection.Add(id);
    }

    private void Move(CtfEventParticipant participant)
    {
        moveMember = participant.MembershipId;
        destination = participant.TeamId;
    }

    private IEnumerable<CtfEventSummary> All => (index?.Events ?? []).Where(e => !MyTeams || e.TeamMode && e.Registered);
    private IEnumerable<CtfEventSummary> Visible => All.Where(e => filter switch
        {
            "mine" => e.Registered || e.CanManage,
            "open" => e.EndsAtUtc > Now,
            "done" => e.EndsAtUtc <= Now,
            _ => true
        })
        .Where(e => Matches(e.Title, search) || Matches(e.MyTeamName, search))
        .OrderBy(e => e.EndsAtUtc <= Now).ThenBy(e => e.EndsAtUtc <= Now ? -e.EndsAtUtc.Ticks : e.StartsAtUtc.Ticks);
    private static bool Matches(string? value, string term) =>
        string.IsNullOrWhiteSpace(term) || value?.Contains(term.Trim(), StringComparison.OrdinalIgnoreCase) == true;
    private static string Time(DateTime value) => value.ToLocalTime().ToString("d. MMM yyyy · HH.mm", Danish);
    private static string Mode(CtfEventSummary item) => !item.TeamMode ? "Individuel" : item.Formation switch
    {
        "groups" => "LUP-grupper",
        "teacher" => "Underviseren danner teams",
        _ => "Vælg selv team"
    };
    private string Status(CtfEventSummary item) => Now < item.StartsAtUtc ? "Planlagt" :
        Now < item.EndsAtUtc ? "I gang" : "Afsluttet";
    private string Color(CtfEventSummary item) => Now < item.StartsAtUtc ? "future" :
        Now < item.EndsAtUtc ? "live" : "done";

    public void Dispose()
    {
        lifetime.Cancel();
        lifetime.Dispose();
    }
}
