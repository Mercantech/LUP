using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;
using Mercantec.Tech.Web.Games;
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
    }

    [Fact]
    public async Task PersonalCollectionUsesOnlyTheSignedInPlayersEarnedGameMedals()
    {
        using var context = await LearningUiTestContext.CreateAsync(new OverviewTransport(),
            configure: services => services.AddSingleton<DailyGameProgressClient>());
        var gallery = context.Render<EarnedGameBadges>();
        var links = gallery.FindAll(".badge-card").Select(link => link.GetAttribute("href") ?? "").ToArray();
        Assert.Equal(["/badges/wordle-100-dage", "/badges/wordle-250-dage", "/badges/taljagt-100-dage"], links);
        await context.Auth.LogoutLocalAsync();
        gallery.WaitForAssertion(() => Assert.Empty(gallery.FindAll(".badge-card")));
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
