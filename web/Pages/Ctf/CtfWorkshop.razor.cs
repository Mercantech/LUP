using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Activity;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Pages.Ctf;

public partial class CtfWorkshop : IDisposable
{
    [Inject] private HttpClient Http { get; set; } = null!;
    [Inject] private NavigationManager Nav { get; set; } = null!;
    [Inject] private ActionCenterService Actions { get; set; } = null!;
    [Inject] private IJSRuntime Js { get; set; } = null!;
    [Parameter] public bool IsTeacher { get; set; }
    [Parameter] public Guid? SelectedId { get; set; }
    [SupplyParameterFromQuery(Name = "notice")] public Guid? NoticeId { get; set; }

    private const string Api = "ctf/workshop";
    private const string Home = "/ctf/vaerksted";
    private CtfWorkshopIndex? index;
    private CtfWorkshopDetail? detail;
    private CtfWorkshopDraft draft = new();
    private readonly Dictionary<Guid, string> assets = [];
    private (Guid?, Guid?, bool)? route;
    private CancellationTokenSource lifetime = new();
    private bool editing, loading, busy;
    private string? error, notice;
    private string feedback = "", attempt = "", original = "";
    private bool Dirty => editing && JsonSerializer.Serialize(draft) != original;

    protected override async Task OnParametersSetAsync()
    {
        if (route == (SelectedId, NoticeId, IsTeacher)) return;
        route = (SelectedId, NoticeId, IsTeacher);
        await Load();
    }

    private async Task Load()
    {
        lifetime.Cancel();
        lifetime.Dispose();
        lifetime = new CancellationTokenSource();
        var token = lifetime.Token;
        editing = busy = false;
        index = null;
        detail = null;
        feedback = attempt = "";
        loading = true;
        await Run(async ct =>
        {
            using var response = await Http.GetAsync(SelectedId is Guid id ? $"{Api}/{id}" : Api, ct);
            if (SelectedId == null) index = await Read<CtfWorkshopIndex>(response, ct);
            else
            {
                detail = await Read<CtfWorkshopDetail>(response, ct);
                if (detail is { Row.Mine: true } && NoticeId is Guid noticeId)
                    await Actions.MarkReadAsync("ctf-review", noticeId);
            }
        });
        if (!token.IsCancellationRequested) loading = false;
    }

    private async Task Run(Func<CancellationToken, Task> work)
    {
        if (busy) return;
        var ct = lifetime.Token;
        busy = true;
        error = notice = null;
        try { await work(ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException or OperationCanceledException)
        {
            if (!ct.IsCancellationRequested) error = "Der er ikke forbindelse til værkstedet. Prøv igen.";
        }
        finally { if (!ct.IsCancellationRequested) busy = false; }
    }

    private async Task<T?> Read<T>(HttpResponseMessage response, CancellationToken ct) where T : class
    {
        if (response.IsSuccessStatusCode)
        {
            var result = await response.Content.ReadFromJsonAsync<T>(ct);
            ct.ThrowIfCancellationRequested();
            return result ?? throw new JsonException();
        }
        var body = await response.Content.ReadAsStringAsync(ct);
        ct.ThrowIfCancellationRequested();
        error = (int)response.StatusCode switch
        {
            403 or 404 => "Opgaven er ikke tilgængelig. Kontrollér køen, hvis du er ved at vurdere den.",
            413 => "Filen er for stor til at blive overført.",
            _ => "Handlingen kunne ikke gennemføres. Kontrollér felterne, og prøv igen."
        };
        try
        {
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.ValueKind == JsonValueKind.Object &&
                json.RootElement.TryGetProperty("error", out var message) && message.ValueKind == JsonValueKind.String)
                error = message.GetString();
        }
        catch (JsonException) { }
        return null;
    }

    private void Edit()
    {
        error = notice = null;
        assets.Clear();
        draft = detail == null ? new() :
            JsonSerializer.Deserialize<CtfWorkshopDraft>(JsonSerializer.Serialize(detail.Draft))!;
        if (draft.Flags.Count == 0) draft.Flags.Add("");
        if (detail != null)
        {
            var skip = draft.Dynamic && draft.Template == "csv" ? 1 : 0;
            foreach (var (asset, file) in draft.AssetIds.Zip(detail.Materials.Skip(skip))) assets[asset] = file.Name;
        }
        original = JsonSerializer.Serialize(draft);
        editing = true;
    }

    private async Task Leave(LocationChangingContext context)
    {
        if (Dirty && !await Js.InvokeAsync<bool>("confirm", "Forlad værkstedet uden at gemme dine ændringer?"))
            context.PreventNavigation();
    }

    private async Task CancelEdit()
    {
        if (Dirty && !await Js.InvokeAsync<bool>("confirm", "Kassér dine ændringer?")) return;
        editing = false;
        error = null;
    }

    private Task Save() => Run(async ct =>
    {
        using var response = detail == null ? await Http.PostAsJsonAsync(Api, draft, ct)
            : await Http.PutAsJsonAsync($"{Api}/{detail.Row.ChallengeId}", draft, ct);
        if (await Read<CtfWorkshopDetail>(response, ct) is not { } saved) return;
        editing = false;
        detail = saved;
        attempt = "";
        if (SelectedId == null) Nav.NavigateTo($"{Home}/{saved.Row.ChallengeId}");
        else notice = $"Version {saved.Row.Number} er gemt.";
    });

    private Task Act(CtfWorkshopRow row, string action, string? input = null) => Run(async ct =>
    {
        using var response = await Http.PostAsJsonAsync($"{Api}/{row.ChallengeId}/{action}",
            new CtfWorkshopAction(row.Revision, input), ct);
        if (await Read<CtfWorkshopDetail>(response, ct) is not { } result) return;
        if (action == "take")
        {
            Nav.NavigateTo($"{Home}/{row.ChallengeId}");
            return;
        }
        detail = result;
        attempt = "";
        notice = action switch
        {
            "submit" => "Opgaven er indsendt. Du får besked i LUP, når den er vurderet.",
            "check" => $"Du har verificeret {result.Verified.Length} af {result.Answers.Length} flag.",
            "return" => "Din feedback er sendt til forfatteren.",
            "approve" => "Opgaven kan nu vælges til en konkurrence.",
            _ => null
        };
    });

    private Task Upload(InputFileChangeEventArgs selection) => Run(async ct =>
    {
        const long max = 100L * 1024 * 1024;
        if (selection.FileCount + draft.AssetIds.Count > 20)
        {
            error = "Du kan vedhæfte op til 20 filer.";
            return;
        }
        foreach (var file in selection.GetMultipleFiles(20))
        {
            if (file.Size < 1 || file.Size > max)
            {
                error = $"{file.Name} er tom eller større end 100 MiB.";
                return;
            }
            using var data = new MultipartFormDataContent();
            data.Add(new StreamContent(file.OpenReadStream(max, ct)), "file", file.Name);
            using var response = await Http.PostAsync($"{Api}/materials", data, ct);
            if (await Read<CtfWorkshopUpload>(response, ct) is not { } asset) return;
            draft.AssetIds.Add(asset.Id);
            assets[asset.Id] = asset.Name;
        }
    });

    private static string Status(string state) => state switch
    {
        "technical" => "Afventer teknisk godkendelse",
        "lab-rejected" => "Miljø afvist",
        "returned" => "Skal rettes",
        "submitted" => "Indsendt",
        "review" => "Under vurdering",
        "approved" => "Godkendt",
        _ => "Kladde"
    };

    public void Dispose()
    {
        lifetime.Cancel();
        lifetime.Dispose();
    }
}
