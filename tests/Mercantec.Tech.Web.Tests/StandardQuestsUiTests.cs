using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Pages.Courses.Template;

namespace Mercantec.Tech.Web.Tests;

public sealed class StandardQuestsUiTests
{
    [Fact]
    public async Task Teacher_can_choose_main_courses_and_electives_for_one_quest()
    {
        using var api = new CatalogApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<StandardQuests>();
        page.Find(".standard-quest-tools button").Click();
        page.Find(".standard-quest-form input[maxlength=200]").Input("Video af dit projekt");
        Assert.True(page.Find("button[type=submit]").HasAttribute("disabled"));
        string? RewardValue(int index) => page.FindAll(".standard-quest-form input[type=number]")[index].GetAttribute("value");
        Assert.Equal("125", RewardValue(0));
        Assert.Equal("25", RewardValue(1));
        page.Find(".standard-quest-fields select").Change("side");
        Assert.Equal("40", RewardValue(0));
        Assert.Equal("20", RewardValue(1));
        page.FindAll(".standard-quest-form input[type=number]")[0].Change("150");
        page.Find(".standard-quest-fields select").Change("daily");
        Assert.Equal("150", RewardValue(0));
        Assert.Equal("10", RewardValue(1));
        page.FindAll(".standard-quest-form input[type=number]")[1].Change("40");

        page.Find(".standard-quest-plans button").Click();
        Assert.Equal(9, page.FindAll(".standard-quest-plan-option input[checked]").Count);
        page.Find(".standard-quest-plans button").Click();
        foreach (var plan in new[] { "H2", "Machine Learning" })
            page.FindAll(".standard-quest-plan-option").Single(label => label.TextContent.Trim() == plan)
                .QuerySelector("input")!.Change(true);

        page.Find(".standard-quest-form").Submit();
        page.WaitForAssertion(() => Assert.Equal(["h2", "machine-learning"], api.Saved?.PlanSlugs ?? []));
        Assert.Equal(150, api.Saved?.RewardXp);
        Assert.Equal(40, api.Saved?.RewardGold);
        Assert.Contains("150 XP", page.Find(".standard-quest-item [data-reward=xp]").TextContent);
        Assert.Contains("40 guld", page.Find(".standard-quest-item [data-reward=gold]").TextContent);
        Assert.Contains("H2 · Machine Learning", page.Find(".standard-quest-plan-list").TextContent);
        page.Find(".standard-quest-tools select").Change("machine-learning");
        Assert.Single(page.FindAll(".standard-quest-item"));
        page.Find(".standard-quest-tools select").Change("h3");
        Assert.Empty(page.FindAll(".standard-quest-item"));
    }

    private sealed class CatalogApi : HttpMessageHandler
    {
        public SaveStandardQuest? Saved { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.AbsolutePath != "/api/standard-quests") return new(HttpStatusCode.NotFound);
            if (request.Method == HttpMethod.Get)
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(Array.Empty<StandardQuestView>()) };

            Saved = await request.Content!.ReadFromJsonAsync<SaveStandardQuest>(ct);
            var view = new StandardQuestView(Guid.NewGuid(), Saved!.Title, Saved.Description,
                Saved.SubmissionMode, Saved.Kind, Saved.Required, 1, Saved.PlanSlugs,
                Saved.RewardXp ?? QuestRewards.XpOnApproval, Saved.RewardGold ?? QuestRewards.GoldOnApproval);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(view) };
        }
    }
}
