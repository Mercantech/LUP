using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;
using Mercantec.Tech.Web.Pages.KnowledgeChecks;

namespace Mercantec.Tech.Web.Tests;

public sealed class TeacherTrialQuizPollTests
{
    [Fact]
    public void DemoQuizAllowsChangingAnAnswerAndGradesAllQuestionsWithoutServices()
    {
        using var context = new BunitContext();
        var page = context.Render<TeacherTrialQuiz>();
        page.FindAll("input")[1].Change("1");
        page.Find(".trial-next").Click();
        page.FindAll("input")[2].Change(true);
        page.FindAll("input")[0].Change(true);
        page.Find(".trial-back").Click();
        Assert.True(page.FindAll("input")[1].HasAttribute("checked"));
        page.FindAll("input")[0].Change("0");
        page.Find(".trial-next").Click();
        page.Find(".trial-next").Click();
        Assert.True(page.Find(".trial-submit").HasAttribute("disabled"));
        page.Find("textarea").Input("  GIT   status ");
        page.Find(".trial-submit").Click();
        Assert.Equal("3 af 3 rigtige", page.Find(".trial-score").TextContent);
        Assert.Equal(3, page.FindAll(".trial-feedback").Count);
        page.Find(".trial-reset").Click();
        Assert.Empty(page.FindAll(".trial-feedback, input[checked]"));
    }

    [Fact]
    public void ManualGradingAndReleaseAreSeparateLocalSteps()
    {
        using var context = new BunitContext();
        var quiz = new KnowledgeCheckTrial("Kortsvar", [
            new(Guid.NewGuid(), "short", "Hvad betyder det?", [], [], [], true, "Forklaring", null)
        ], true, false);
        var page = context.Render<TeacherTrialQuiz>(p => p.Add(c => c.Source, quiz));
        page.Find("textarea").Input("Mit svar");
        page.Find(".trial-submit").Click();
        Assert.Empty(page.FindAll(".trial-feedback, .trial-release"));
        Assert.True(page.Find(".trial-grade").HasAttribute("disabled"));
        page.Find(".trial-mark").Change("no");
        page.Find("textarea").Input("Uddyb din konklusion.");
        page.Find(".trial-grade").Click();
        Assert.Empty(page.FindAll(".trial-score"));
        Assert.DoesNotContain("Forklaring", page.Markup);
        page.Find(".trial-release").Click();
        Assert.Equal("0 af 1 rigtige", page.Find(".trial-score").TextContent);
        Assert.Contains("Uddyb din konklusion.", page.Find(".trial-feedback").TextContent);
        Assert.Contains("Forklaring", page.Find(".trial-feedback").TextContent);
    }

    [Fact]
    public void PracticeChecksLockAnswersAndUnsavedLinksAreValidated()
    {
        using var context = new BunitContext();
        var quiz = new KnowledgeCheckTrial("Øvelse", [
            new(Guid.NewGuid(), "boolean", "Er dette sandt?", ["Sandt", "Falsk"], [0], [], false,
                "Fælles forklaring", "javascript:void(0)", ["Godt", "Prøv igen"])
        ], false, true);
        var page = context.Render<TeacherTrialQuiz>(p => p.Add(c => c.Source, quiz));
        page.FindAll("input")[1].Change("1");
        page.Find(".trial-check").Click();
        Assert.True(page.Find("fieldset").HasAttribute("disabled"));
        Assert.Contains("Prøv igen", page.Find(".trial-feedback").TextContent);
        Assert.Contains("Sandt", page.Find(".trial-feedback").TextContent);
        Assert.Empty(page.FindAll("a"));
        page.Find(".trial-submit").Click();
        Assert.Equal("0 af 1 rigtige", page.Find(".trial-score").TextContent);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task PublishedTrialReadsOnlyItsOwnSnapshotAndNeverStartsAnAttempt(bool teacher, bool preview)
    {
        var id = Guid.NewGuid();
        using var handler = new TrialOnly(id);
        await using var context = await LearningUiTestContext.CreateAsync(handler, teacher: teacher, preview: preview);
        var page = context.Render<Trial>(p => p.Add(c => c.DistributionId, id));
        if (!teacher)
        {
            Assert.Empty(page.FindAll(".trial-quiz"));
            Assert.Equal(0, handler.Requests);
            return;
        }

        page.WaitForElement(".trial-quiz input").Change("0");
        page.Find(".trial-submit").Click();
        Assert.Equal("1 af 1 rigtige", page.Find(".trial-score").TextContent);
        page.Find(".trial-reset").Click();
        Assert.Equal(1, handler.Requests);
    }

    private sealed class TrialOnly(Guid id) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal($"/api/knowledge-checks/publications/{id}/trial", request.RequestUri?.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new KnowledgeCheckTrial("Holdets prøve", [
                    new(Guid.NewGuid(), "single", "Vælg A", ["A", "B"], [0], [], false, "Godt", null)
                ], false, false))
            });
        }
    }

    [Theory]
    [InlineData("after-vote", true, true)]
    [InlineData("closed", false, true)]
    [InlineData("teacher", false, false)]
    public void TrialVoteCannotLeakLiveResponsesOrChangeThePoll(string mode, bool beforeClose, bool afterClose)
    {
        using var context = new BunitContext();
        var source = new PollView(Guid.NewGuid(), Guid.NewGuid(), "Hold", "Vælg", "choice", ["A", "B"],
            "closed", mode, true, 240, true, 0, "Hemmeligt", 173, [123, 50], ["Privat"], DateTime.UtcNow);
        var page = context.Render<TeacherTrialPoll>(p => p.Add(c => c.Source, source));
        Assert.Empty(page.FindAll(".poll-results, [aria-pressed=true]"));
        page.FindAll(".poll-answer")[0].Click();
        page.Find(".poll-submit-row button").Click();
        Assert.Contains("prøvesvar", page.Find(".poll-submit-row").TextContent);
        Assert.Equal(beforeClose, page.FindAll(".poll-results").Count > 0);
        page.FindAll(".poll-answer")[1].Click();
        page.Find(".poll-submit-row button").Click();
        page.Find(".trial-close").Click();
        Assert.Equal(afterClose, page.FindAll(".poll-results").Count > 0);
        if (afterClose) Assert.Equal("5", page.Find(".poll-participation strong").TextContent);
        Assert.DoesNotContain("Privat", page.Markup);
        Assert.DoesNotContain("Hemmeligt", page.Markup);
        Assert.Equal(new[] { 123, 50 }, source.Counts);
        page.Find(".trial-reset").Click();
        Assert.Empty(page.FindAll(".poll-results, [aria-pressed=true], .trial-close"));
    }

    [Fact]
    public void DemoPollCanTestTextAnswersAndResetWithoutAnApi()
    {
        using var context = new BunitContext();
        var page = context.Render<TeacherTrialPoll>();
        page.Find("select").Change("text");
        page.Find("textarea").Input("Prøvetekst");
        page.Find(".poll-submit-row button").Click();
        Assert.Contains("underviser", page.Find(".poll-results-wait").TextContent);
        page.Find(".trial-close").Click();
        Assert.Empty(page.FindAll(".poll-results"));
        page.Find(".trial-reset").Click();
        Assert.True(page.Find(".poll-submit-row button").HasAttribute("disabled"));
    }
}
