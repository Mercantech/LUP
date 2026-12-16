using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;
using Mercantec.Tech.Web.Pages.Learning;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class StudentQuestUiTests
{
    [Fact]
    public async Task Across_holds_includes_personal_progress_daily_links_rewards_and_project_words()
    {
        using var api = new QuestApi();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<Assignments>();

        page.WaitForAssertion(() => Assert.Equal("2 af 4 løst", page.Find(".my-progress strong").TextContent.Trim()));
        Assert.Equal("Mine quests", page.Find("h1").TextContent);
        Assert.Contains("Alle mine hold", page.Find(".assignment-hold select").TextContent);
        Assert.DoesNotContain("Skjult kladde", page.Markup);
        var entries = page.FindAll(".my-row");
        Assert.Equal(4, entries.Count);
        Assert.Contains("Præsentation", entries[0].TextContent);
        Assert.Contains("Indløs", entries[0].TextContent);
        Assert.Contains("32 guld", page.Find(".my-row.ready [data-reward=gold]").TextContent);
        Assert.Contains("97 XP", page.Find(".my-row.ready [data-reward=xp]").TextContent);
        Assert.Contains("Daglig quest", entries[1].TextContent);
        Assert.Equal($"/projects/group/{api.Project}/notes", entries[1].QuerySelector("a.secondary")!.GetAttribute("href"));
        Assert.Equal("42", page.Find(".my-words progress").GetAttribute("value"));
        Assert.Equal("100", page.Find(".my-words progress").GetAttribute("max"));
        Assert.Contains("Pingvinerne", entries[2].TextContent);
        Assert.Equal($"/projects/group/{api.Project}/git", entries[2].QuerySelector("a.secondary")!.GetAttribute("href"));
        Assert.Contains("Indløst", entries[3].TextContent);
        Assert.DoesNotContain(api.Requests, path => path.StartsWith("submissions"));

        page.Find(".my-filters select").Change("project");
        Assert.Single(page.FindAll(".my-row"));
        page.Find(".my-filters select").Change("all");
        page.FindAll(".my-filters button").Single(b => b.TextContent.Contains("Klar til indløsning")).Click();
        Assert.Single(page.FindAll(".my-row"));
        page.Find(".my-row.ready .claim-button").Click();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".my-row.ready, .claim-button")));
        page.Find(".my-empty button").Click();
        Assert.Equal(2, page.FindAll(".my-row.claimed").Count);
        Assert.Single(api.Requests, r => r.EndsWith("/claim"));
        Assert.Empty(api.Unexpected);
    }

    [Fact]
    public async Task A_new_day_does_not_hide_unclaimed_log_rewards_and_hold_scope_keeps_other_quests_out()
    {
        using var api = new QuestApi { PreviousDay = true };
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<Assignments>();
        var ready = page.WaitForElement(".my-row.ready");
        Assert.Contains("Gårsdagens logbog", ready.TextContent);
        Assert.Equal($"/quests/{api.Pending}", ready.QuerySelector("h3 a")!.GetAttribute("href"));

        var nav = context.Services.GetRequiredService<NavigationManager>();
        await page.InvokeAsync(() => nav.NavigateTo($"/afleveringer?hold={api.First}"));
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".my-row").Count));
        Assert.DoesNotContain("Gårsdagens logbog", page.Markup);
        Assert.DoesNotContain("Netværksøvelse", page.Markup);
        Assert.Empty(api.Unexpected);
    }

    [Fact]
    public async Task An_unavailable_reward_service_allows_opening_tasks_but_never_manufactures_claims()
    {
        using var api = new QuestApi { NoRewards = true };
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<Assignments>();
        page.WaitForAssertion(() => Assert.Contains("kunne ikke hente", page.Find(".status-error").TextContent));
        Assert.Equal(4, page.FindAll(".my-row.unknown").Count);
        Assert.Empty(page.FindAll(".claim-button, .my-progress"));
        Assert.Equal(4, page.FindAll(".my-row a.secondary").Count);
        api.NoRewards = false;
        page.Find(".status-error button").Click();
        page.WaitForElement(".my-row.ready .claim-button");
        Assert.Empty(api.Unexpected);
    }

    private sealed class QuestApi : HttpMessageHandler
    {
        public Guid First { get; } = Guid.NewGuid();
        private readonly Guid _second = Guid.NewGuid(), _daily = Guid.NewGuid(), _readme = Guid.NewGuid(), _done = Guid.NewGuid();
        public Guid Project { get; } = Guid.NewGuid();
        public Guid Pending { get; } = Guid.NewGuid();
        public bool PreviousDay { get; init; }
        public bool NoRewards { get; set; }
        public ConcurrentQueue<string> Requests { get; } = [];
        public ConcurrentQueue<string> Unexpected { get; } = [];
        private bool _claimed;

        private QuestRewardOverviewDto Overview => new(LearningUiTestContext.AccountId, 100, 500,
            _claimed ? [] : [new(Pending, PreviousDay ? "Gårsdagens logbog" : "Præsentation", 32, 97, DateTimeOffset.UtcNow.AddDays(-1))],
            _claimed ? [_done, Pending] : [_done]);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.PathAndQuery["/api/".Length..];
            Requests.Enqueue(path);
            if (path == "quests/holds") return Json(new LearningHold[] { new(First, "H1", false), new(_second, "H2", false) });
            if (path == $"quests?holdId={First}") return Json(new QuestView[] {
                new(_readme, First, "Skriv README", "Forklar dit projekt", "group", true, null, false,
                    AllowedGroupIds: [Project], ProjectRequirement: "readme"),
                new(_daily, First, "Skriv i logbogen", "Hvad lavede du i dag?", "individual", true, null, false,
                    Kind: "daily", AllowedGroupIds: [Project], ProjectRequirement: "logbook"),
                new(Guid.NewGuid(), First, "Skjult kladde", "", "group", false, null, false) });
            if (path == $"quests?holdId={_second}")
            {
                List<QuestView> tasks = [new(_done, _second, "Netværksøvelse", "", "individual", true, null, false)];
                if (!PreviousDay) tasks.Add(new(Pending, _second, "Præsentation", "", "group", true, null, false));
                return Json(tasks);
            }
            if (path == $"materials?holdId={First}") return Json(Array.Empty<CourseMaterialView>());
            if (path == $"groups?holdId={First}") return Json(Array.Empty<LearningGroupView>());
            if (path == "group-projects") return Json(new GroupProjectBoard(
                [new(Project, First, Guid.NewGuid(), "H1", "", "", "Team", "", "Pingvinerne", "", "", null, null, 1, false,
                    true, [], [], [], null, 0, 0, "ready", "synced", false,
                    [new(_readme, "Skriv README", null, false, true, null, 0, [], 0, "readme", 100, 42)], false, false, false)],
                false, [], false, 1, 0));
            if (path == "quest-rewards/me")
                return NoRewards ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)) : Json(Overview);
            if (path == $"quest-rewards/{Pending}/claim" && request.Method == HttpMethod.Post)
            {
                _claimed = true;
                return Json(new QuestRewardClaimDto(true, Overview));
            }
            Unexpected.Enqueue(path);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private static Task<HttpResponseMessage> Json<T>(T body) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) });
    }
}
