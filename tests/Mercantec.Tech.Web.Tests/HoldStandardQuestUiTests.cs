using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;
using Mercantec.Tech.Web.Learning;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class HoldStandardQuestUiTests
{
    [Fact]
    public async Task PersonalDailyQuestTakesTheStudentDirectlyToTheCorrectProjectLogbook()
    {
        using var api = new HoldApi { Teacher = false };
        var project = Guid.NewGuid();
        api.Automatic = [new(Guid.NewGuid(), api.HoldId, "Min projektlog", "Skriv om dagens arbejde.", "individual",
            true, null, CanManage: false, Kind: "daily", AllowedGroupIds: [project], ProjectRequirement: "logbook")];
        await using var context = await LearningUiTestContext.CreateAsync(api, configure: services => services.AddSingleton<GroupSetsClient>());

        var page = context.Render<HoldQuests>(parameters => parameters.Add(p => p.HoldId, api.HoldId));

        var link = page.WaitForElement($".my-row.open a[href='/projects/group/{project}/notes']");
        Assert.Equal("Åbn logbog", link.TextContent);
        Assert.Empty(page.FindAll(".my-row button"));
        Assert.Empty(page.FindAll(".status-error"));
    }

    [Fact]
    public async Task TeacherCanOpenButNotEditOrCopyAutomaticQuestsOnTheHold()
    {
        using var api = new HoldApi();
        api.Automatic = [new(Guid.NewGuid(), api.HoldId, "Projektbillede", "Tilføj et billede.", "group", true, null,
            CanManage: true, ProjectRequirement: "image", ProjectAutomationPaused: true)];
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true,
            configure: services => services.AddSingleton<GroupSetsClient>());

        var page = context.Render<HoldQuests>(parameters => parameters.Add(p => p.HoldId, api.HoldId));

        var row = page.WaitForElement(".hq-quest");
        Assert.Contains("Projektquest på pause", row.TextContent);
        Assert.Equal("Se afleveringer", row.QuerySelector(".hq-actions a")!.TextContent);
        Assert.Empty(row.QuerySelectorAll(".hq-actions button"));
    }

    [Fact]
    public async Task TeacherCanAddQuestsFromBothCatalogScopesAndSeeTheDraftsOnTheHold()
    {
        using var api = new HoldApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true,
            configure: services => services.AddSingleton<GroupSetsClient>());
        var page = context.Render<HoldQuests>(parameters => parameters.Add(p => p.HoldId, api.HoldId));
        page.Find(".hq-heading button.secondary").Click();
        Assert.DoesNotContain("Træn en model", page.Find(".quest-picker").TextContent);
        var added = page.FindAll(".quest-picker-list li").Single(row => row.TextContent.Contains("Giv feedback"));
        Assert.Contains("På holdet", added.TextContent);
        Assert.True(added.QuerySelector("input")!.HasAttribute("disabled"));

        void Select(string title) => page.FindAll(".quest-picker-option")
            .Single(option => option.QuerySelector("strong")!.TextContent == title).QuerySelector("input")!.Change(true);

        Select("Video af dit projekt");
        page.Find(".quest-picker-scope select").Change("all");
        Select("Træn en model");
        Assert.Equal("Tilføj valgte (2)", page.Find(".quest-picker button.action").TextContent.Trim());
        page.Find(".quest-picker button.action").Click();

        page.WaitForAssertion(() =>
        {
            Assert.Empty(page.FindAll(".quest-picker"));
            Assert.Contains("2 standardquests er tilføjet som kladder.", page.Markup);
            Assert.Equal(new[] { api.Video.Id, api.Elective.Id }.Order(), api.Selected.Order());
            var video = page.FindAll(".hq-quest").Single(row => row.TextContent.Contains(api.Video.Title));
            Assert.Equal("Kladde", video.QuerySelector(".pill")!.TextContent);
            Assert.Equal("150 XP", video.QuerySelector(".hq-detail [data-reward=xp]")!.TextContent.Trim());
            Assert.Equal("40 guld", video.QuerySelector(".hq-detail [data-reward=gold]")!.TextContent.Trim());
        });
    }

    private sealed class HoldApi : HttpMessageHandler
    {
        public Guid HoldId { get; } = Guid.NewGuid();
        public bool Teacher { get; init; } = true;
        public StandardQuestView Video { get; } = new(Guid.NewGuid(), "Video af dit projekt", "Vis projektet.",
            "individual", "side", false, 1, ["h3"], 150, 40);
        public StandardQuestView Elective { get; } = new(Guid.NewGuid(), "Træn en model", "Test resultatet.",
            "individual", "main", true, 1, ["machine-learning"], 125, 25);
        private readonly StandardQuestView _feedback = new(Guid.NewGuid(), "Giv feedback", "", "individual", "side", false, 1, ["h3"], 40, 20);
        public Guid[] Selected { get; private set; } = [];
        public QuestView[] Automatic { get; set; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            switch (request.RequestUri!.AbsolutePath)
            {
                case "/api/quest-rewards/me":
                    return Json(new QuestRewardOverviewDto(LearningUiTestContext.AccountId, 0, 0, [], []));
                case "/api/group-projects":
                    return Json(new GroupProjectBoard([], false, [], false, 1, 0));
                case "/api/quests/holds":
                    return Json(new[] { new LearningHold(HoldId, "H3", CanManage: Teacher) });
                case "/api/quests":
                    return Json(new[] { Video, Elective }.Where(q => Selected.Contains(q.Id))
                        .Select(q => new QuestView(Guid.NewGuid(), HoldId, q.Title, q.Description, q.SubmissionMode,
                            Published: false, DeadlineUtc: null, CanManage: true, Kind: q.Kind, Required: q.Required,
                            RewardXp: q.RewardXp, RewardGold: q.RewardGold)).Concat(Automatic).ToArray());
            }

            if (request.RequestUri.AbsolutePath != $"/api/holds/{HoldId:D}/standard-quests")
                return Json(Array.Empty<object>());
            if (request.Method == HttpMethod.Get)
                return Json(new HoldStandardQuestCatalog("h3", [_feedback, Elective, Video], [_feedback.Id, ..Selected]));

            Selected = (await request.Content!.ReadFromJsonAsync<AddStandardQuests>(ct))!.QuestIds;
            return Json(new AddedStandardQuests(Selected.Length));
        }

        private static HttpResponseMessage Json<T>(T body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
    }
}
