using System.Net.Http.Json;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Pages.Ctf;

public partial class CtfLabs
{
    [Parameter] public bool IsTeacher { get; set; }
    [Parameter] public bool IsManager { get; set; }
    private CtfLabOverview? overview;
    private bool busy, adding;
    private string? error, notice;
    private string filter = "approved", source = "git", title = "", description = "", domains = "", commit = "";
    private IBrowserFile? archive;
    private Guid? reviewing;
    private string feedback = "", digest = "";
    private readonly HashSet<string> allowed = [];

    private IEnumerable<(string Key, string Text)> Tabs
    {
        get
        {
            yield return ("approved", "Katalog");
            yield return ("mine", "Mine miljøer");
            if (IsManager) yield return ("pending", "Til vurdering");
        }
    }

    private static bool Matches(CtfLabInfo item, string key) => key == "mine" ? item.Mine : item.State == key;
    private static string Date(DateTime value) => value.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
    private void Filter(string key) { filter = key; notice = error = null; }
    private void Review(Guid id) { reviewing = id; feedback = digest = ""; allowed.Clear(); }
    private void Toggle(string name, bool on) { if (on) allowed.Add(name); else allowed.Remove(name); }

    protected override Task OnInitializedAsync() => Reload();
    private Task Reload() => Run(Load);
    private async Task Load()
    {
        using var response = await Http.GetAsync("ctf/labs");
        overview = await CtfLabsClient.Read<CtfLabOverview>(response);
    }

    private async Task Run(Func<Task> action)
    {
        if (busy) return;
        busy = true;
        error = notice = null;
        try { await action(); }
        catch (Exception ex) { error = CtfLabsClient.Error(ex); }
        finally { busy = false; }
    }

    private Task Submit() => Run(async () =>
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(title), "title");
        form.Add(new StringContent(description), "description");
        form.Add(new StringContent(domains), "domains");
        if (source == "git") form.Add(new StringContent(commit.Trim()), "gitHubCommit");
        else
        {
            if (archive is null or { Size: <= 0 or > 20971520 })
                throw new HttpRequestException("Vælg en ZIP på højst 20 MB.");
            form.Add(new StreamContent(archive.OpenReadStream(20971520)), "archive", "source.zip");
        }
        using var response = await Http.PostAsync("ctf/labs/versions", form);
        await CtfLabsClient.Check(response);
        title = description = commit = domains = "";
        archive = null;
        adding = false;
        filter = "mine";
        notice = "Miljøet er sendt til teknisk vurdering.";
        await Load();
    });

    private Task Save() => Run(async () =>
    {
        using var response = await Http.PutAsJsonAsync("ctf/labs/settings", overview!.Settings);
        await CtfLabsClient.Check(response);
        notice = "Indstillingerne er gemt.";
        await Load();
    });

    private Task Decide(Guid id, bool approve) => Run(async () =>
    {
        var request = new CtfLabApproval(approve, feedback, approve ? digest : null, allowed.ToArray());
        using var response = await Http.PostAsJsonAsync($"ctf/labs/versions/{id:D}/review", request);
        await CtfLabsClient.Check(response);
        reviewing = null;
        notice = approve ? "Versionen er godkendt og kan vælges i kataloget." : "Opretteren kan nu se din feedback.";
        await Load();
    });

    private Task Files(Guid id) => Run(() => CtfLabsClient.Open(Http, JS, $"files/{id:D}"));
    private Task Download(Guid id) => Run(async () =>
    {
        using var response = await Http.GetAsync($"ctf/labs/versions/{id:D}/archive");
        await CtfLabsClient.Check(response);
        using var file = new DotNetStreamReference(await response.Content.ReadAsStreamAsync());
        await using var module = await JS.InvokeAsync<IJSObjectReference>("import", "./Pages/Ctf/CtfLabs.razor.js");
        await module.InvokeVoidAsync("downloadSource", $"ctf-{id:N}.zip", file);
    });
}
