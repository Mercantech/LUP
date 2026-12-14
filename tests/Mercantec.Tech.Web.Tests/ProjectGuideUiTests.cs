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
        Assert.Equal(2, page.FindAll(".student input").Count);
        Next();
        page.Find(".step textarea").Input("klasse/spil");
        Next();
        page.Find(".step .choice input").Change(true);
        Next();
        page.WaitForElement(".numbers");
        Assert.Contains("2", page.FindAll(".numbers b")[2].TextContent);
        Assert.Contains("2 muligheder", page.Markup);
        Assert.Null(api.Confirmed);
        page.Find(".footer button").Click();
        Next();
        Next();
        page.WaitForAssertion(() => Assert.NotNull(api.Confirmed));
        var setup = api.Confirmed!;
        Assert.True(setup.Video);
        Assert.False(setup.PublishVideo);
        Assert.True(Assert.Single(setup.Standards).Selected);
        Assert.Equal(2, setup.Groups().Count());
        Assert.Equal(api.Student, setup.Pupils.Single(p => p.Name == "Ali").UserSub);
        Assert.Null(setup.Pupils.Single(p => p.Name == "Maja").UserSub);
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
        public Guid Student { get; } = Guid.NewGuid();
        public Guid Hold { get; } = Guid.NewGuid();
        public ProjectHoldGuide? Confirmed { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            static HttpResponseMessage Result<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
            switch (request.RequestUri!.AbsolutePath)
            {
                case "/api/forloeb/guide": return Result(new GuideOptions([], [], null));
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
