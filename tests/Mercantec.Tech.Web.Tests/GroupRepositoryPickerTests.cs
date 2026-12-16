using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;
using Mercantec.Tech.Web.Learning;
using Mercantec.Tech.Web.Notion;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class GroupRepositoryPickerTests
{
    private const string Starter = "Mercantec-GHC/spil-start";

    [Fact]
    public async Task OnlyAvailableStandardStillRequiresExplicitSelectionAndNeverRequestsATree()
    {
        using var api = new Fixture { Offer = new(0, true, [], false, true) };
        await using var context = await Create(api);
        ChooseProjectRepository? selection = null;
        var page = context.Render<GroupRepositoryPicker>(p => p.Add(c => c.HoldId, api.Hold)
            .Add(c => c.SelectionChanged, value => selection = value));
        page.WaitForElement(".repository-select option[value=standard]");
        Assert.Null(selection);
        Assert.Contains("forbundet til GitHub", page.Find(".repository-notice").TextContent);
        page.Find(".repository-select").Change("standard");
        Assert.Equal(new ChooseProjectRepository(null, 0), selection);
        Assert.Contains("starter tomt", page.Find(".repository-preview").TextContent);
        Assert.Empty(api.Previews);
        page.Find(".repository-select").Change("");
        Assert.Null(selection);
    }

    [Fact]
    public async Task FilesAreGroupedUnderTheirActualParentsAndFoldersAreKeyboardButtons()
    {
        using var api = new Fixture { Offer = new(5, false, [new(Starter, "Klar til spil", ["old.txt"])], true, false) };
        await using var context = await Create(api);
        ChooseProjectRepository? selection = null;
        var page = context.Render<GroupRepositoryPicker>(p => p.Add(c => c.HoldId, api.Hold)
            .Add(c => c.SelectionChanged, value => selection = value));
        page.WaitForElement(".repository-select option[value='" + Starter + "']");
        Assert.Empty(page.FindAll("option[value=standard]"));
        Assert.Null(selection);
        Assert.Contains("på pause", page.Find(".repository-notice").TextContent);
        page.Find(".repository-select").Change(Starter);
        page.WaitForElement(".repository-tree");
        Assert.Equal(new ChooseProjectRepository(Starter, 5), selection);
        Assert.Equal("?version=5&template=Mercantec-GHC%2Fspil-start", Assert.Single(api.Previews));
        Assert.DoesNotContain("old.txt", page.Markup);
        Assert.Contains("udsnit", page.Find(".repository-info").TextContent);
        Assert.Equal(["assets", "src", "ui"], page.FindAll(".repository-folder bdi").Select(n => n.TextContent).ToArray());
        Assert.Equal(["icon.svg", "Menu.cs", "Program.cs", "README.md"],
            page.FindAll(".repository-file bdi").Select(n => n.TextContent).ToArray());
        page.Find("button.repository-folder[title='src/']").Click();
        Assert.Equal("false", page.Find("button.repository-folder[title='src/']").GetAttribute("aria-expanded"));
        Assert.DoesNotContain("Menu.cs", page.Find(".repository-tree").TextContent);
        Assert.Contains("icon.svg", page.Find(".repository-tree").TextContent);
        page.Find(".repository-expand").Click();
        Assert.Contains("Menu.cs", page.Find(".repository-tree").TextContent);
        page.Find(".repository-expand").Click();
        Assert.Equal("README.md", Assert.Single(page.FindAll(".repository-file bdi")).TextContent);
    }

    [Fact]
    public async Task DelayedPreviewCannotOverwriteALaterStandardSelection()
    {
        using var api = new Fixture { Pending = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var context = await Create(api);
        ChooseProjectRepository? selection = null;
        var page = context.Render<GroupRepositoryPicker>(p => p.Add(c => c.HoldId, api.Hold)
            .Add(c => c.SelectionChanged, value => selection = value));
        page.WaitForElement(".repository-select option[value=standard]");
        page.Find(".repository-select").Change("standard");
        var first = page.Find(".repository-select").ChangeAsync(new() { Value = Starter });
        page.WaitForAssertion(() => Assert.Contains("Henter filer", page.Find(".repository-preview").TextContent));
        Assert.Null(selection);
        page.Find(".repository-select").Change("standard");
        api.Pending.SetResult(Fixture.Preview());
        await first;
        Assert.Equal(new ChooseProjectRepository(null, api.Offer.Version), selection);
        Assert.Empty(page.FindAll(".repository-tree, .repository-error"));
    }

    [Fact]
    public async Task APreviewFailureRequiresRetryAndChangedSettingsRequireANewSelection()
    {
        using var api = new Fixture { PreviewFailure = HttpStatusCode.BadGateway };
        await using var context = await Create(api);
        ChooseProjectRepository? selection = null;
        var page = context.Render<GroupRepositoryPicker>(p => p.Add(c => c.HoldId, api.Hold)
            .Add(c => c.SelectionChanged, value => selection = value));
        page.WaitForElement(".repository-select option[value=standard]");
        page.Find(".repository-select").Change(Starter);
        page.WaitForElement(".retry-preview");
        Assert.Null(selection);
        api.PreviewFailure = null;
        page.Find(".retry-preview").Click();
        page.WaitForElement(".repository-tree");
        Assert.Equal(new ChooseProjectRepository(Starter, api.Offer.Version), selection);
        api.PreviewFailure = HttpStatusCode.Conflict;
        page.Find(".repository-select").Change("");
        page.Find(".repository-select").Change(Starter);
        page.WaitForElement(".reload-repositories");
        Assert.Null(selection);
        Assert.Empty(page.FindAll(".repository-tree"));
        api.Offer = new(14, true, [], false, false);
        page.Find(".reload-repositories").Click();
        page.WaitForElement(".repository-select option[value=standard]");
        Assert.Null(selection);
        page.Find(".repository-select").Change("standard");
        Assert.Equal(new ChooseProjectRepository(null, 14), selection);
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(4, true)]
    public async Task PreviouslyChosenTemplateMustStillMatchTheHoldAndBePreviewed(int version, bool valid)
    {
        using var api = new Fixture();
        await using var context = await Create(api);
        var previous = new ChooseProjectRepository(Starter, version);
        var changes = new List<ChooseProjectRepository?>();
        var page = context.Render<GroupRepositoryPicker>(p => p.Add(c => c.HoldId, api.Hold).Add(c => c.Batch, true)
            .Add(c => c.InitialSelection, previous).Add(c => c.SelectionChanged, value => changes.Add(value)));
        page.WaitForElement(".repository-select option[value=standard]");
        Assert.Null(changes.First());
        Assert.Contains("alle grupper i runden", page.Find(".repository-choice label").TextContent);
        if (valid) page.WaitForElement(".repository-tree");
        Assert.Equal(valid ? previous : null, changes.Last());
        Assert.Equal(valid, api.Previews.Count != 0);
    }

    [Fact]
    public async Task SingleStudentAndGroupNameSurviveOfferLoadFailureAndServerVersionConflict()
    {
        using var api = new Fixture { RejectSave = true, OfferUnavailable = true };
        await using var context = await Create(api);
        var page = context.Render<HoldGroups>(p => p.Add(c => c.HoldId, api.Hold));
        page.WaitForElement(".reload-repositories");
        page.Find(".hold-members-table input").Change(true);
        page.Find(".hold-group-name input").Change("Kodeugler");
        Assert.True(page.Find(".save-group").HasAttribute("disabled"));
        page.Find("form.with-repository").Submit();
        Assert.Empty(api.Created);
        api.OfferUnavailable = false;
        page.Find(".reload-repositories").Click();
        page.WaitForElement(".repository-select option[value=standard]");
        Assert.True(page.Find(".save-group").HasAttribute("disabled"));
        page.Find(".repository-select").Change(Starter);
        page.WaitForElement(".repository-tree");
        Assert.False(page.Find(".save-group").HasAttribute("disabled"));
        page.Find("form.with-repository").Submit();
        page.WaitForElement(".hold-manual-inputs [role=alert]");
        Assert.Equal(new ChooseProjectRepository(Starter, 4), Assert.Single(api.Created).Repository);
        Assert.True(page.Find(".hold-members-table input").HasAttribute("checked"));
        Assert.Equal("Kodeugler", page.Find(".hold-group-name input").GetAttribute("value"));
        Assert.True(page.Find(".save-group").HasAttribute("disabled"));
        Assert.Empty(page.FindAll(".repository-tree"));

        api.RejectSave = false;
        page.WaitForElement(".repository-select option[value=standard]");
        page.Find(".repository-select").Change("standard");
        page.Find("form.with-repository").Submit();
        page.WaitForElement(".hold-groups-notice");
        var retried = api.Created.Last();
        Assert.Equal("Kodeugler", retried.Name);
        Assert.Equal(api.Members[0].Id, Assert.Single(retried.MembershipIds));
        Assert.Equal(new ChooseProjectRepository(null, 5), retried.Repository);
        Assert.True(page.Find(".save-group").HasAttribute("disabled"));
        Assert.DoesNotContain("starter tomt", page.Find(".repository-preview").TextContent);
    }

    [Fact]
    public async Task ExistingGroupCanBeEditedWithoutChoosingAnotherRepository()
    {
        using var api = new Fixture { OfferUnavailable = true };
        await using var context = await Create(api);
        var page = context.Render<HoldGroups>(p => p.Add(c => c.HoldId, api.Hold));
        page.WaitForElement(".hold-saved-groups .hold-group-card .actions button").Click();
        Assert.Empty(page.FindAll(".repository-picker"));
        page.Find(".hold-group-name input").Change("Nyt navn");
        Assert.False(page.Find(".save-group").HasAttribute("disabled"));
        page.Find("form.hold-group-form").Submit();
        page.WaitForAssertion(() => Assert.NotNull(api.Edited));
        Assert.Equal("Nyt navn", api.Edited!.Name);
        Assert.Null(api.Edited.Repository);
        Assert.Empty(api.Created);
    }

    [Fact]
    public async Task RouletteKeepsDrawnNamesWhenChangingTemplatesAndSendsOneRepositoryPerRound()
    {
        using var api = new Fixture { RejectSave = true };
        await using var context = await Create(api);
        var page = context.Render<HoldGroups>(p => p.Add(c => c.HoldId, api.Hold));
        page.WaitForElement(".repository-select option[value=standard]");
        page.Find(".repository-select").Change("standard");
        page.FindAll(".hold-group-modes button")[1].Click();
        page.Find(".hold-roulette-form input[type=number]").Change("1");
        page.Find(".hold-roulette-form").Submit();
        page.WaitForElement(".hold-group-preview .repository-select option[value=standard]");
        Assert.True(page.Find(".save-batch").HasAttribute("disabled"));
        string[] Names() => page.FindAll(".hold-group-preview .hold-group-card input")
            .Select(input => input.GetAttribute("value")!).ToArray();
        var original = Names();
        Assert.Equal(2, original.Length);
        page.Find(".repository-select").Change(Starter);
        page.WaitForElement(".repository-tree");
        page.Find(".save-batch").Click();
        page.WaitForElement(".hold-group-preview [role=alert]");
        Assert.Equal(original, Names());
        Assert.True(page.Find(".save-batch").HasAttribute("disabled"));
        api.RejectSave = false;
        page.WaitForElement(".repository-select option[value=standard]");
        page.Find(".repository-select").Change(Starter);
        page.WaitForElement(".repository-tree");
        Assert.Equal(original, Names());
        page.Find(".save-batch").Click();
        page.WaitForElement(".hold-groups-notice");
        var batch = api.Batches.Last();
        Assert.Equal(new ChooseProjectRepository(Starter, 5), batch.Repository);
        Assert.All(batch.Groups, g => Assert.Null(g.Repository));
        Assert.Equal(original, batch.Groups.Select(g => g.Name).ToArray());
        Assert.Equal(api.Members.Select(m => m.Id).Order(), batch.Groups.SelectMany(g => g.MembershipIds).Order());
        page.Find(".hold-roulette-form").Submit();
        Assert.True(page.WaitForElement(".save-batch").HasAttribute("disabled"));
    }

    private static Task<LearningUiTestContext> Create(Fixture api) =>
        LearningUiTestContext.CreateAsync(api, teacher: true, configure: services =>
        {
            services.AddSingleton<NotionClient>();
            services.AddSingleton<GroupSetsClient>();
        });

    private sealed class Fixture : HttpMessageHandler
    {
        public Guid Hold { get; } = Guid.NewGuid();
        public GroupRepositoryOffer Offer { get; set; } = new(4, true, [new(Starter, "Grundprojekt", [])], false, false);
        public List<string> Previews { get; } = [];
        public NotionHoldMember[] Members { get; } = [new(Guid.NewGuid(), "Ali", []), new(Guid.NewGuid(), "Maja", [])];
        public bool RejectSave { get; set; }
        public bool OfferUnavailable { get; set; }
        public List<SaveNotionGroup> Created { get; } = [];
        public List<SaveNotionGroupBatch> Batches { get; } = [];
        public SaveNotionGroup? Edited { get; private set; }
        private readonly Guid _group = Guid.NewGuid();
        public HttpStatusCode? PreviewFailure { get; set; }
        public TaskCompletionSource<HttpResponseMessage>? Pending { get; init; }

        private static HttpResponseMessage Result<T>(T value, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = JsonContent.Create(value) };

        public static HttpResponseMessage Preview() => Result(new GroupRepositoryTree(Starter,
            ["README.md", "src/", "src/ui/Menu.cs", "src/Program.cs", "src/ui/", "assets/icon.svg"], true));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            var path = req.RequestUri!.AbsolutePath;
            var options = $"/api/github-classroom/holds/{Hold}/group-repositories";
            if (path == options && req.Method == HttpMethod.Get)
                return OfferUnavailable ? Result(new { error = "unavailable" }, HttpStatusCode.ServiceUnavailable) : Result(Offer);
            if (path == options + "/preview" && req.Method == HttpMethod.Get)
            {
                Previews.Add(req.RequestUri.Query);
                if (Pending != null) return await Pending.Task;
                if (PreviewFailure is { } status)
                    return Result(new { error = status == HttpStatusCode.Conflict ? "Holdets valg er ændret." : "GitHub svarer ikke." }, status);
                return Preview();
            }
            if (path == "/api/notion/holds") return Result(new[] { new NotionHold(Hold, "H2", true) });
            if (path == $"/api/notion/holds/{Hold}/members") return Result(Members);
            if (path == $"/api/holds/{Hold}/group-sets") return Result(Array.Empty<GroupSetView>());
            var groups = $"/api/notion/holds/{Hold}/groups";
            var group = new NotionGroupView(_group, Hold, "Gemt gruppe", 1, [new(Members[0].Id, "Ali")]);
            if (path == groups && req.Method == HttpMethod.Get) return Result(new[] { group });
            if (path == $"{groups}/{_group}" && req.Method == HttpMethod.Put)
            {
                Edited = await req.Content!.ReadFromJsonAsync<SaveNotionGroup>(ct);
                return Result(group);
            }
            if ((path == groups || path == groups + "/batch") && req.Method == HttpMethod.Post)
            {
                if (path == groups) Created.Add((await req.Content!.ReadFromJsonAsync<SaveNotionGroup>(ct))!);
                else Batches.Add((await req.Content!.ReadFromJsonAsync<SaveNotionGroupBatch>(ct))!);
                if (!RejectSave) return path == groups ? Result(group) : Result(new[] { group });
                Offer = Offer with { Version = Offer.Version + 1 };
                return Result(new { error = "repository_options_changed" }, HttpStatusCode.Conflict);
            }
            throw new InvalidOperationException(req.RequestUri.ToString());
        }
    }
}
