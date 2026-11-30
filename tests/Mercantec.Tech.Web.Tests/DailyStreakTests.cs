using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;
using Mercantec.Tech.Web.Demo;
using Mercantec.Tech.Web.Games;
using Mercantec.Tech.Web.Pages;
using Mercantec.Tech.Web.Public;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class DailyStreakTests
{
    [Fact]
    public void BrokenStreakKeepsTheMedalButUsesCurrentDaysForTheNextOne()
    {
        using var context = new BunitContext();
        var panel = context.Render<DailyStreak>(parameters => parameters
            .Add(x => x.Game, DailyGameIds.Word).Add(x => x.Streak, 2)
            .Add(x => x.BestStreak, 101).Add(x => x.ShowMilestones, true));

        Assert.Contains("248 dage igen", panel.Markup);
        Assert.Equal("2", panel.Find("progress").GetAttribute("value"));
        Assert.Equal("250", panel.Find("progress").GetAttribute("max"));
        Assert.Contains("Optjent", panel.Find("li").TextContent);
        Assert.Equal("/images/badges/daily/dagens-ord-250.webp", panel.Find(".streak-emblem").GetAttribute("src"));
    }

    [Fact]
    public void ActivityAlwaysShowsEveryNamedTierAndThePlayersNextTarget()
    {
        using var context = new BunitContext();
        var game = DailyGameProgressCatalog.Find(DailyGameIds.Numbers)!;
        var history = new DailyHistory([], 120, 50, 2, 101, 1, false) { AsOf = new DateOnly(2026, 11, 28) };
        var panel = context.Render<DailyGameActivityPanel>(p => p.Add(x => x.Game, game).Add(x => x.History, history));

        var levels = panel.Find(".milestone-levels");
        Assert.Null(levels.Closest("details"));
        var links = levels.QuerySelectorAll("li > a");
        Assert.Equal(5, links.Length);
        for (var i = 0; i < links.Length; i++)
        {
            var days = DailyGameProgressCatalog.BadgeMilestones[i];
            Assert.Equal(DailyGameProgressCatalog.BadgeTierName(days), links[i].QuerySelector(".level-name")?.TextContent);
            Assert.Equal(DailyGameProgressCatalog.BadgeArtPath(game.Id, days), links[i].QuerySelector("img")?.GetAttribute("src"));
            Assert.Equal("/badges/" + DailyGameProgressCatalog.BadgeId(game.Id, days), links[i].GetAttribute("href"));
        }
        Assert.Equal("Lille", panel.Find("li.is-earned .level-name").TextContent);
        Assert.Equal("Mellem", panel.Find("li.is-next .level-name").TextContent);
        Assert.Contains("248 dage igen", panel.Find(".streak-goal").TextContent);
    }

    [Fact]
    public async Task PersonalCollectionUsesOnlyTheSignedInPlayersEarnedGameMedals()
    {
        using var context = await LearningUiTestContext.CreateAsync(new OverviewTransport(),
            configure: services => services.AddSingleton<DailyGameProgressClient>());
        var gallery = context.Render<EarnedGameBadges>();
        var families = gallery.FindComponents<GameBadgeFamily>();
        Assert.Equal([DailyGameProgressCatalog.Wordle, DailyGameIds.Numbers], families.Select(family => family.Instance.Game.Id));
        Assert.Equal<int?[]>([251, 100], families.Select(family => family.Instance.BestStreak).ToArray());
        foreach (var family in families)
        {
            foreach (var days in DailyGameProgressCatalog.BadgeMilestones)
                Assert.Single(family.FindAll($"a[href='/badges/{DailyGameProgressCatalog.BadgeId(family.Instance.Game.Id, days)}']"));
        }
        await context.Auth.LogoutLocalAsync();
        gallery.WaitForAssertion(() => Assert.Empty(gallery.FindComponents<GameBadgeFamily>()));
    }

    [Fact]
    public void WordleSearchIncludesBothTheFirstWinAndTheStreakFamily()
    {
        var results = PublicCatalog.Search("Wordle").Where(hit => hit.Kind == "Badgekrav").Select(hit => hit.Href);
        Assert.Equal(new[] { "/badges/wordle-win", "/badges#spil-wordle" }, results);
    }

    [Theory]
    [InlineData("Taljagt 100", "/badges/taljagt-100-dage")]
    [InlineData("Taljagt 1.000", "/badges/taljagt-1000-dage")]
    [InlineData("1000 Taljagt", "/badges/taljagt-1000-dage")]
    [InlineData("Wordle niveau 2", "/badges/wordle-250-dage")]
    [InlineData("Dagens Wordle – 365 dage i træk", "/badges/wordle-365-dage")]
    [InlineData("Dagens Wordle – Mega", "/badges/wordle-500-dage")]
    [InlineData("Dagens ord", "/badges#spil-dagens-ord")]
    [InlineData("Dagens ord 365", "/badges/dagens-ord-365-dage")]
    [InlineData("Taljagt lille", "/badges/taljagt-100-dage")]
    [InlineData("Mega Dagens ord", "/badges/dagens-ord-500-dage")]
    [InlineData("Wordle ultra mega", "/badges/wordle-1000-dage")]
    public void SearchGroupsGamesAndReturnsAnExactMilestoneWhenSpecified(string query, string path)
    {
        var result = Assert.Single(PublicCatalog.Search(query), hit => hit.Kind == "Badgekrav");
        Assert.Equal(path, result.Href);
    }

    [Fact]
    public async Task LibraryBadgeCountCountsEachVisibleFamilyOnce()
    {
        using var context = await LearningUiTestContext.CreateAsync(new OverviewTransport(),
            configure: services => services.AddSingleton<LearningContext>());
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("/library?category=badges");
        var library = context.Render<Library>();
        var families = library.FindComponents<GameBadgeFamily>();
        Assert.Equal(DailyGameProgressCatalog.Games.Count, families.Count);
        Assert.All(families, family => Assert.Null(family.Instance.BestStreak));
        var count = library.Find(".library-categories button[aria-pressed='true'] .library-count");
        Assert.Equal((library.FindAll(".library-badge").Count + families.Count).ToString(), count.TextContent);
    }

    private sealed class OverviewTransport : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.EndsWith("/api/games/progress/overview", request.RequestUri!.AbsolutePath);
            var overview = new DailyGamesOverview(new DateOnly(2026, 11, 28),
            [
                new(DailyGameProgressCatalog.Wordle, DailyGameDayStatus.Completed, 4, 251, 300),
                new(DailyGameIds.Word, DailyGameDayStatus.NotStarted, 0, 0, 0),
                new(DailyGameIds.Numbers, DailyGameDayStatus.Playing, 0, 100, 100)
            ]) { NextRoundAt = DateTimeOffset.UtcNow.AddHours(2) };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(overview) });
        }
    }
}
