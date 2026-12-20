using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Pages.KnowledgeChecks;

namespace Mercantec.Tech.Web.Tests;

public sealed class KnowledgeCheckResultsTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task StudentAndTeacherPreviewNeverLoadResults(bool teacher, bool preview)
    {
        using var api = new ResultsApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher, preview);
        var page = context.Render<Results>(p => p.Add(c => c.DistributionId, api.Publication));

        Assert.Contains("holdets undervisere", page.Markup);
        Assert.Empty(page.FindAll(".report-sections"));
        Assert.Equal(0, api.Requests);
    }

    [Fact]
    public async Task DistributionUsesGradedAnswersAndOptionCountsWithoutNamesOrEarlierAttempts()
    {
        using var api = new ResultsApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<Results>(p => p.Add(c => c.DistributionId, api.Publication));

        page.WaitForElement(".report-sections button:first-child").Click();
        Assert.Equal(new[] { "80 %", "2", "2" }, page.FindAll(".report-sections strong").Select(node => node.TextContent).ToArray());
        Assert.DoesNotContain("Maj", page.Markup);
        Assert.DoesNotContain("Første svar", page.Markup);
        Assert.Contains("Vælg to", page.Find(".question-row summary").TextContent);
        Assert.Equal(new[] { "2 af 2", "1 af 2" }, page.FindAll(".question-row:first-child li strong").Select(node => node.TextContent).ToArray());
        Assert.Contains("1 afventer vurdering", page.FindAll(".question-row")[2].TextContent);
        page.Find("select").Change("order");
        Assert.Contains("Sandt?", page.Find(".question-row summary").TextContent);
        page.Find("input[type=checkbox]").Change(true);
        Assert.Contains("Vælg to", Assert.Single(page.FindAll(".question-row")).TextContent);
        Assert.Equal(1, api.Requests);
    }

    [Fact]
    public async Task ParticipantLinkTargetsLatestAttemptAndRetainsDraftCommentsAcrossViews()
    {
        using var api = new ResultsApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<Results>(p => p.Add(c => c.DistributionId, api.Publication));

        page.WaitForElement("textarea").Input("Kommentar på tidligere forsøg");
        Assert.Contains("Tidligere forsøg", page.Find(".report-review").TextContent);
        page.Find(".report-sections button:nth-child(2)").Click();
        page.Find("input[type=search]").Input("maJ");
        Assert.Single(page.FindAll(".report-participants li"));
        page.Find(".report-participants button").Click();
        Assert.Equal("Nyt svar", page.Find("blockquote").TextContent);
        page.Find("textarea").Input("Godt forklaret");
        page.Find(".report-review .action").Click();

        page.WaitForAssertion(() => Assert.Contains("Vurderingen er gemt.", page.Markup));
        Assert.Equal(new KnowledgeCheckGrade(true, "Godt forklaret"), api.Grade);
        Assert.Equal("Første svar", page.Find("blockquote").TextContent);
        Assert.Equal("Kommentar på tidligere forsøg", page.Find("textarea").GetAttribute("value") ?? page.Find("textarea").TextContent);
        Assert.Equal("1", page.Find(".report-sections button:last-child strong").TextContent);
        Assert.Equal(3, api.Requests);
    }

    private sealed class ResultsApi : HttpMessageHandler
    {
        public Guid Publication { get; } = Guid.NewGuid();
        public int Requests { get; private set; }
        public KnowledgeCheckGrade? Grade { get; private set; }
        private readonly Guid _latest = Guid.NewGuid(), _other = Guid.NewGuid(), _earlier = Guid.NewGuid();
        private readonly Guid _short = Guid.NewGuid(), _boolean = Guid.NewGuid(), _multiple = Guid.NewGuid();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            var path = $"/api/knowledge-checks/publications/{Publication}";
            if (request.Method == HttpMethod.Put)
            {
                Assert.Equal($"{path}/attempts/{_latest}/grades/{_short}", request.RequestUri?.AbsolutePath);
                Grade = await request.Content!.ReadFromJsonAsync<KnowledgeCheckGrade>(ct);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal($"{path}/report", request.RequestUri?.AbsolutePath);
            var pending = new List<KnowledgeCheckPendingGrade> { new(_earlier, _short, "Forklar", "Første svar", "Maj") };
            if (Grade is null) pending.Add(new(_latest, _short, "Forklar", "Nyt svar", "Maj"));
            var now = DateTime.UtcNow;
            var report = new KnowledgeCheckReport(
                new(Publication, Guid.NewGuid(), "Opgave", "", "H1", null, 3, Guid.NewGuid(), "H1", 2, true,
                    true, "manual", false, null, null, 0, now),
                [new(_latest, "Maj", Grade is null ? "submitted" : "graded", now), new(_other, "Ida", "graded", now)],
                [
                    new(_boolean, "Sandt?", "boolean", ["Ja", "Nej"], [2, 0], 2, 2, 2),
                    new(_multiple, "Vælg to", "multiple", ["A", "B"], [2, 1], 1, 2, 2),
                    new(_short, "Forklar", "short", [], [], Grade?.Correct == true ? 2 : 1, Grade is null ? 1 : 2, 2)
                ], pending.ToArray());
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(report) };
        }
    }
}
