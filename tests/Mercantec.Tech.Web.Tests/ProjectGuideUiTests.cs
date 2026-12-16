using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;

namespace Mercantec.Tech.Web.Tests;

public sealed class ProjectGuideUiTests
{
    [Fact]
    public async Task LectioPreviewExcludesExistingHoldsAndReplaysConfirmedRosterIntoSetup()
    {
        using var api = new GuideApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<HoldCreationGuide>(p => p.Add(c => c.StartLectio, true)
            .Add(c => c.Existing, new Dictionary<string, Guid> { ["existing"] = Guid.NewGuid() }));
        page.WaitForElement("option[value=existing]");
        Assert.True(page.Find("option[value=existing]").HasAttribute("disabled"));
        page.Find("select").Change("new");
        page.WaitForAssertion(() => Assert.Contains("2 elever fra Lectio", page.Markup));
        Assert.Contains("1 uden tilknyttet konto", page.Markup);
        void Next() => page.Find(".footer .action").Click();
        Next();
        page.Find("select").Change("h2");
        page.WaitForElement(".choice input").Change(true);
        Next();
        page.Find("select").Change("solo");
        string[] Names() => page.FindAll(".student input").Select(i => i.GetAttribute("value")!).ToArray();
        var original = Names();
        Assert.Equal(2, original.Distinct().Count());
        Assert.All(original, name => Assert.DoesNotContain(" · ", name));
        page.Find(".student .suggest-name").Click();
        Assert.NotEqual(original[0], Names()[0]);
        Assert.Equal(original[1], Names()[1]);
        page.Find(".student input").Input("Blå Bjørne");
        Next();
        Assert.Equal("Mercantec-GHC/fag-blaa-bjoerne-…", page.Find(".repo-name").TextContent);
        Assert.Contains("Alle kan se koden", page.Find(".repo-visibility").TextContent);
        page.Find(".subject-name").Input("C# udvikling");
        Assert.Equal("Mercantec-GHC/csharp-udvikling-blaa-bjoerne-…", page.Find(".repo-name").TextContent);
        Assert.Contains("Afventer adgang", page.Find(".notice").TextContent);
        page.Find(".step textarea").Input("klasse/spil");
        Next();
        page.Find(".step .choice input").Change(true);
        Next();
        page.WaitForElement(".numbers");
        Assert.Contains("2", page.FindAll(".numbers b")[2].TextContent);
        Assert.Contains("Nye repos er offentlige", page.Find(".repo-visibility").TextContent);
        Assert.Contains("2 muligheder", page.Markup);
        Assert.Null(api.Confirmed);
        page.Find(".footer button").Click();
        Next();
        Next();
        page.WaitForAssertion(() => Assert.NotNull(api.Confirmed));
        var setup = api.Confirmed!;
        Assert.Equal("C# udvikling", setup.SubjectName);
        Assert.Equal("Blå Bjørne", setup.Pupils[0].Group);
        Assert.Equal(original[1], setup.Pupils[1].Group);
        Assert.True(setup.Video);
        Assert.False(setup.PublishVideo);
        Assert.True(Assert.Single(setup.Standards).Selected);
        Assert.Equal(2, setup.Groups().Count());
        Assert.Equal(api.Student, setup.Pupils.Single(p => p.Name == "Ali").UserSub);
        Assert.Null(setup.Pupils.Single(p => p.Name == "Maja").UserSub);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DraftResumesWithNewNamesAndAutomaticOrganization(bool managed)
    {
        var binding = Guid.NewGuid();
        var draft = new ProjectHoldGuide
        {
            Name = "Spil", Lectio = true, LectioKey = "new", Step = 3, BindingId = Guid.NewGuid(), GroupMode = "solo",
            Pupils = [new() { Name = "Maja", LectioId = "2", Group = "1 · Maja" },
                      new() { Name = "Ali", LectioId = "1", Group = "Pixel" }]
        };
        using var api = new GuideApi { Options = new([], [new(draft.BindingId.Value, "Anden"), new(binding, "Mercantec-GHC")], draft, managed) };
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<HoldCreationGuide>();
        page.WaitForElement(".message .action").Click();
        page.WaitForElement(".student input");
        var names = page.FindAll(".student input");
        Assert.DoesNotContain("Maja", names[0].GetAttribute("value"));
        Assert.Equal("Pixel", names[1].GetAttribute("value"));
        page.Find("select").Change("random");
        var first = page.Find(".student input").GetAttribute("value");
        page.Find(".student .suggest-name").Click();
        var group = Assert.Single(page.FindAll(".student input").Select(el => el.GetAttribute("value")).Distinct());
        Assert.NotEqual(first, group);
        void Next() => page.Find(".footer .action").Click();
        Next();
        Assert.Empty(page.FindAll(".notice"));
        var repo = Assert.Single(page.FindAll(".repo-name")).TextContent;
        Assert.Equal($"Mercantec-GHC/{ProjectNames.RepositoryPrefix("Spil", group!)}-…", repo);
        Next();
        Next();
        Assert.Equal("1", page.FindAll(".numbers b")[3].TextContent);
        Assert.Equal(repo, page.Find(".repo-name").TextContent);
        Next();
        page.WaitForAssertion(() => Assert.NotNull(api.Confirmed));
        Assert.Equal(managed ? (Guid?)null : binding, api.Confirmed!.BindingId);
        Assert.Equal(group, Assert.Single(api.Confirmed.Groups()).Key);
    }

    [Fact]
    public async Task AutomaticQuestsCanBeConfiguredBeforeGroupsExistAndOwnVideoReplacesTheDefault()
    {
        var draft = new ProjectHoldGuide { Name = "Spil", Lectio = true, LectioKey = "new", Step = 5 };
        using var api = new GuideApi { Options = new([], [], draft, true) };
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<HoldCreationGuide>();
        page.WaitForElement(".message .action").Click();
        void Next() => page.Find(".footer .action").Click();
        Assert.Equal("100", page.WaitForElement(".readme-words").GetAttribute("value"));
        Assert.Equal(4, page.FindAll(".goal-choice input[checked]").Count);
        page.Find(".readme-words").Input("9");
        Next();
        Assert.Contains("10 og 2000", page.Find(".word-error").TextContent);
        Assert.Empty(page.FindAll(".automatic-review"));

        page.Find(".readme-words").Input("180");
        page.Find(".use-image").Change(false);
        page.Find(".step .choice input").Change(true);
        Assert.True(page.Find(".use-video").HasAttribute("disabled"));
        Assert.False(page.Find(".use-video").HasAttribute("checked"));
        Assert.Contains("erstatter", page.Find(".own-video").TextContent);
        Next();
        var summary = page.WaitForElement(".automatic-review").TextContent;
        Assert.Contains("README på 180 ord", summary);
        Assert.Contains("Beskrivelse på 30 ord", summary);
        Assert.DoesNotContain("Demovideo", summary);
        Assert.DoesNotContain("Projektbillede", summary);
        Next();
        page.WaitForAssertion(() => Assert.NotNull(api.Confirmed));
        Assert.True(api.Confirmed!.Video);
        Assert.Equal(new ProjectQuestOptions(ReadmeWords: 180, Image: false), api.Confirmed.ProjectQuests);
    }

    [Fact]
    public async Task GuideOnlyOffersApprovedTemplatesWithManagedAccess()
    {
        var binding = Guid.NewGuid();
        var draft = new ProjectHoldGuide { Name = "Spil", Lectio = true, LectioKey = "new", Step = 4 };
        using var api = new GuideApi { Options = new([], [new(binding, "Mercantec-GHC")], draft, true, ["school/starter"]) };
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<HoldCreationGuide>();
        page.WaitForElement(".message .action").Click();
        page.WaitForElement(".approved").Change(true);
        Assert.Empty(page.FindAll("textarea"));
        page.Find(".git-access").Change(binding.ToString());
        page.Find("textarea").Input("school/starter\nschool/private");
        page.Find(".git-access").Change("");
        page.Find(".notice button").Click();
        void Next() => page.Find(".footer .action").Click();
        Next();
        Next();
        Assert.Contains("2 muligheder", page.Markup);
        Next();
        page.WaitForAssertion(() => Assert.NotNull(api.Confirmed));
        Assert.Null(api.Confirmed!.BindingId);
        Assert.Equal("school/starter", Assert.Single(api.Confirmed.TemplateNames()));
    }

    [Fact]
    public async Task TeacherCanFilterAGroupDeliveryWithoutCountingTwoParticipantsAsTwoSubmissions()
    {
        using var api = new GuideApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<GroupProjectBoardPanel>(p => p.Add(c => c.HoldId, api.Hold));
        page.WaitForElement(".totals");
        Assert.Equal(new[] { "2", "1", "2", "1" }, page.FindAll(".totals b").Select(el => el.TextContent).ToArray());
        page.Find("select").Change("done");
        Assert.Contains("Atlas", Assert.Single(page.FindAll("article")).TextContent);
        page.Find("select").Change("video");
        Assert.Contains("Nova", Assert.Single(page.FindAll("article")).TextContent);
        page.Find("select").Change("missing");
        Assert.Empty(page.FindAll("article"));
        Assert.Contains("Noor", page.Find(".attention").TextContent);
    }

    private sealed class GuideApi : HttpMessageHandler
    {
        public GuideOptions Options { get; init; } = new([], [], null);
        public Guid Student { get; } = Guid.NewGuid();
        public Guid Hold { get; } = Guid.NewGuid();
        public ProjectHoldGuide? Confirmed { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            static HttpResponseMessage Result<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
            switch (request.RequestUri!.AbsolutePath)
            {
                case "/api/forloeb/guide": return Result(Options);
                case "/api/lectio/holds/tracked": return Result(new { holds = new[] {
                    new { lectioHoldKey = "existing", name = "H1" }, new { lectioHoldKey = "new", name = "H2" } } });
                case "/api/lectio/holds/by-lectio/new": return Result(new { members = new[] {
                    new { lectioId = "1", name = "Ali" }, new { lectioId = "2", name = "Maja" }, new { lectioId = "1", name = "Ali" } } });
                case "/api/lectio/auth-links/resolve": return Result(new { links = new[] { new { lectioId = "1", authSub = Student } } });
                case "/api/forloeb/guide/plan/h2": return Result(new GuidePlan(["Fag"], ["Mål"],
                    [new(Guid.NewGuid(), "Planlæg", "Lav en plan", "group", "main", true, 1)]));
                case "/api/forloeb/from-lectio":
                    var body = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
                    Confirmed = body.GetProperty("setup").Deserialize<ProjectHoldGuide>(JsonSerializerOptions.Web);
                    return Result(new { id = Guid.NewGuid() });
                case "/api/group-projects":
                    var first = new ProjectCard(Guid.NewGuid(), Hold, Guid.NewGuid(), "H2", "", "H2", "Atlas", "Projektgrupper",
                        "Atlas", "", "", null, null, 0, true, false, ["Ali","Maja"], [], [], null, 1, 3,
                        "ready", "synced", false, [new(Guid.NewGuid(), "Demo", null, true, true, Guid.NewGuid(), 1,
                            [Guid.NewGuid(), Guid.NewGuid()], 0)], false, false, false);
                    return Result(new GroupProjectBoard([first, first with { Id = Guid.NewGuid(), Title = "Nova",
                        GroupName = "Nova", Members = ["Lea"], VideoCount = 0, Quests = [] }], true, ["Noor"], false, 1, 0));
                default: throw new InvalidOperationException(request.RequestUri.ToString());
            }
        }
    }
}
