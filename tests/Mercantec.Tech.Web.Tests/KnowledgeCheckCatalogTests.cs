using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Pages.KnowledgeChecks;

namespace Mercantec.Tech.Web.Tests;

public sealed class KnowledgeCheckCatalogTests
{
    [Fact]
    public async Task CatalogUsesLatestScoreForPracticeAndSeparatesAssignmentsAndEarlierRecords()
    {
        var now = DateTime.UtcNow;
        var practice = Publication("SQL");
        var done = Publication("OOP");
        var hold = Publication("Holdets quiz") with { HoldId = Guid.NewGuid(), HoldName = "Testhold", MaxAttempts = 2 };
        var hidden = Publication("Skjult") with { IsCurrentPractice = false };

        KnowledgeCheckHistory Attempt(KnowledgeCheckPublicationView quiz, int? score, int daysAgo = 0) =>
            new(quiz.Id, Guid.NewGuid(), quiz.Title, "graded", score, 4,
                now.AddDays(-daysAgo).AddMinutes(-4), now.AddDays(-daysAgo), true);

        using var api = new CatalogApi(new([], [done, practice, hold, hidden],
            [Attempt(practice, 4, 1), Attempt(practice, 2), Attempt(done, 4), Attempt(hold, null), Attempt(hidden, 0)], []));
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<Catalog>();
        page.WaitForElement(".knowledge-progress");
        Assert.Equal(["2", "0", "0", "1", "1"], page.FindAll(".knowledge-progress strong").Select(node => node.TextContent).ToArray());
        var cards = page.FindAll(".knowledge-card");
        Assert.Equal(2, cards.Count);
        Assert.Contains("SQL", cards[0].TextContent);
        Assert.Contains("Senest 2/4", cards[0].TextContent);
        Assert.Contains("Bedst 4/4", cards[0].TextContent);
        Assert.Contains("Alle rigtige 4/4", cards[1].TextContent);
        Assert.Contains("Øv mine fejl", page.Find(".knowledge-focus").TextContent);
        Assert.DoesNotContain("Holdets quiz", page.Markup);
        Assert.DoesNotContain("Administrér", page.Markup);
    }

    [Fact]
    public async Task ImprovedScoreAndHoldMistakesDoNotSuggestAnotherRehearsal()
    {
        var quiz = Publication("SQL");
        var hold = Publication("Test") with { HoldId = Guid.NewGuid() };
        var now = DateTime.UtcNow;
        using var api = new CatalogApi(new([], [quiz, hold], [
            new(quiz.Id, Guid.NewGuid(), quiz.Title, "graded", 0, 4, now.AddDays(-2), now.AddDays(-1), true),
            new(quiz.Id, Guid.NewGuid(), quiz.Title, "graded", 4, 4, now.AddMinutes(-4), now, true),
            new(hold.Id, Guid.NewGuid(), hold.Title, "graded", 1, 4, now.AddHours(-2), now.AddHours(-1), true)
        ], []));
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<Catalog>();
        page.WaitForElement(".knowledge-focus");
        Assert.Empty(page.FindAll(".knowledge-focus a[href*='traening']"));
        Assert.Single(page.FindAll(".knowledge-card"));
    }

    private static KnowledgeCheckPublicationView Publication(string title) =>
        new(Guid.NewGuid(), Guid.NewGuid(), title, "", "GF2", 7, 4, null, null, null, true, false,
            "after-submit", true, null, Guid.NewGuid(), 1, DateTime.UtcNow);

    private sealed class CatalogApi(KnowledgeCheckIndex index) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("/api/knowledge-checks", request.RequestUri?.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(index) });
        }
    }
}
