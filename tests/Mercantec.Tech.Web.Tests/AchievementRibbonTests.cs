using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;

namespace Mercantec.Tech.Web.Tests;

public sealed class AchievementRibbonTests
{
    private sealed class NewsApi(AchievementNews news) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/api/achievements/recent", request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(news) });
        }
    }

    [Fact]
    public async Task Expired_items_leave_no_empty_strip_even_if_the_browser_clock_differs()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1234);
        using var api = new NewsApi(new(now, [new("Noah", now.AddMinutes(-5), null, 0)]));
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var ribbon = context.Render<AchievementRibbon>(p => p.Add(r => r.Subject, LearningUiTestContext.AccountId)
            .Add(r => r.Disable, () => { }));
        Assert.Empty(ribbon.FindAll(".achievement-news"));
    }

    [Fact]
    public async Task One_strip_expands_to_all_stories_and_can_be_closed_without_muting()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1234);
        using var api = new NewsApi(new(now, [
            new("Alma", now, "playtest", 3), new("Elias", now.AddMinutes(-1), null, 0),
            new("Freja", now.AddMinutes(-3), "friday", 1), new("Udløbet", now.AddMinutes(-7), null, 0)]));
        await using var context = await LearningUiTestContext.CreateAsync(api);
        bool muted = false;
        var ribbon = context.Render<AchievementRibbon>(p => p.Add(r => r.Subject, LearningUiTestContext.AccountId)
            .Add(r => r.Disable, () => { muted = true; }));
        ribbon.WaitForElement(".expand");
        Assert.Contains("Playtester", ribbon.Find(".lead-story").TextContent);
        Assert.Contains("playtest-3.svg", ribbon.Find(".lead-story img").GetAttribute("src"));
        Assert.Contains("Elias", ribbon.Find(".extra-story").TextContent);
        ribbon.Find(".expand").Click();
        Assert.Equal(3, ribbon.FindAll(".story").Count);
        Assert.Contains("Fancy Friday", ribbon.Find("ol").TextContent);
        Assert.DoesNotContain("Udløbet", ribbon.Markup);
        ribbon.Find(".dismiss").Click();
        Assert.Empty(ribbon.FindAll(".achievement-news"));
        Assert.False(muted);
    }
}
