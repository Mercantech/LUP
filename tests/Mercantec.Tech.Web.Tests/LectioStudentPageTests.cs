using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bunit;
using LectioPage = Mercantec.Tech.Web.Pages.Lectio;

namespace Mercantec.Tech.Web.Tests;

public sealed class LectioStudentPageTests
{
    [Fact]
    public async Task Teacher_preview_uses_the_selected_student_without_fetching_teacher_links()
    {
        using var api = new StudentApi { LinkedId = "preview-student", Failure = "me" };
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true, preview: true);
        var page = context.Render<LectioPage>();

        Assert.Contains("H1", page.WaitForElement(".student-status").TextContent);
        Assert.Empty(page.FindAll("[role=alert]"));
        AssertStudentOnly(page);
    }

    [Fact]
    public async Task No_match_offers_teacher_help_and_rechecks_after_manual_link()
    {
        using var api = new StudentApi();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<LectioPage>();

        Assert.Contains("underviser", page.WaitForElement("h2").TextContent);
        Assert.Contains("Testelev", page.Markup);
        Assert.Empty(page.FindAll("input"));
        Assert.NotNull(page.Find("a[href='/student']"));
        AssertStudentOnly(page);

        api.LinkedId = "qa-1";
        var retry = page.Find("button.action");
        Assert.Equal("Tjek igen", retry.TextContent.Trim());
        retry.Click();

        Assert.Contains("H1", page.WaitForElement(".student-status").TextContent);
        Assert.Empty(api.LinkAttempts);
        AssertStudentOnly(page);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Dismissal_does_not_link_and_recheck_allows_explicit_confirmation(int count)
    {
        using var api = new StudentApi(count);
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<LectioPage>();

        page.WaitForElement("button.secondary").Click();
        Assert.Empty(page.FindAll(".lectio-profile"));
        Assert.Contains("underviser", page.Find("h2").TextContent);
        Assert.DoesNotContain("Vi fandt ingen", page.Markup);
        AssertStudentOnly(page);
        page.Find("button.action").Click();

        page.WaitForAssertion(() => Assert.Equal(count, page.FindAll(".lectio-profile").Count));
        var choices = page.FindAll("input[type=radio]");
        if (count == 1)
            Assert.Empty(choices);
        else
        {
            Assert.True(page.Find("button.action").HasAttribute("disabled"));
            Assert.Contains("H2", page.FindAll(".lectio-profile")[1].TextContent);
            choices[1].Change(true);
        }
        Assert.Empty(api.LinkAttempts);
        Assert.False(page.Find("button.action").HasAttribute("disabled"));
        AssertStudentOnly(page);
        page.Find("button.action").Click();

        Assert.Contains($"H{count}", page.WaitForElement(".student-status").TextContent);
        Assert.Equal($"qa-{count}", Assert.Single(api.LinkAttempts));
        Assert.Contains("koblet", page.Find("[role=status]").TextContent);
        Assert.Equal("80", page.Find("[role=progressbar]").GetAttribute("aria-valuenow"));
        AssertStudentOnly(page);
    }

    [Theory]
    [InlineData("me", false)]
    [InlineData("me/lectio-candidates", false)]
    [InlineData("me/student", true)]
    [InlineData("students/qa-1/studieplan", true)]
    public async Task Failed_reads_hide_raw_errors_and_offer_retry_instead_of_no_match(string path, bool linked)
    {
        using var api = new StudentApi(1) { Failure = path, LinkedId = linked ? "qa-1" : null };
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<LectioPage>();

        var retry = page.WaitForElement("button");
        Assert.Equal("Prøv igen", retry.TextContent.Trim());
        Assert.DoesNotContain("Vi fandt ingen", page.Markup);
        AssertStudentOnly(page);
        api.Failure = null;
        retry.Click();
        page.WaitForElement(linked ? "[role=progressbar]" : ".lectio-profile");
        Assert.Empty(page.FindAll("[role=alert]"));
        Assert.DoesNotContain(page.FindAll("button"), button => button.TextContent.Trim() == "Prøv igen");
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "underviser")]
    [InlineData(HttpStatusCode.Conflict, "underviser")]
    [InlineData(HttpStatusCode.BadGateway, "Prøv igen")]
    public async Task Failed_link_keeps_selection_without_showing_internal_details(HttpStatusCode status, string hint)
    {
        using var api = new StudentApi(2) { Failure = "me/lectio-link", FailureStatus = status };
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<LectioPage>();

        page.WaitForElement("input[type=radio]").Change(true);
        page.Find("button.action").Click();
        Assert.Contains(hint, page.WaitForElement("[role=alert]").TextContent);
        Assert.Equal("qa-1", Assert.Single(api.LinkAttempts));
        Assert.True(page.Find("input[type=radio]").HasAttribute("checked"));
        AssertStudentOnly(page);
    }

    private static void AssertStudentOnly(IRenderedComponent<LectioPage> page)
    {
        foreach (var text in new[] { "lc.mags.dk", "Collector", "lc-logo", "Auth-navn", "Lectio-id", "raw-failure" })
            Assert.DoesNotContain(text, page.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(page.FindAll("[role=tab], .lc-link"));
    }

    private sealed class StudentApi(int count = 0) : HttpMessageHandler
    {
        public string? LinkedId { get; set; }
        public string? Failure { get; set; }
        public HttpStatusCode FailureStatus { get; init; } = HttpStatusCode.BadGateway;
        public List<string> LinkAttempts { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath["/api/lectio/".Length..];
            if (request.Method == HttpMethod.Put && path == "me/lectio-link")
            {
                var payload = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
                LinkAttempts.Add(payload.GetProperty("lectioId").GetString()!);
                if (path != Failure)
                {
                    LinkedId = LinkAttempts.Last();
                    return new(HttpStatusCode.NoContent);
                }
            }
            if (path == Failure)
                return new(FailureStatus) { Content = new StringContent("raw-failure https://lc.mags.dk/ Lectio-Collector") };

            var className = LinkedId == "qa-2" ? "H2" : "H1";
            return path switch
            {
                "me" => Json(new { lectio = LinkedId is null ? null : new { lectioId = LinkedId } }),
                "me/lectio-candidates" => Json(new { authName = "Testelev", candidates = Enumerable.Range(1, count)
                    .Select(i => new { lectioId = $"qa-{i}", name = "Testelev", className = $"H{i}" }) }),
                "me/student" => Json(new { lectioId = LinkedId, className, vuf = new { earned = 8, required = 10, ok = false } }),
                "programmeringselever" => Json(new { students = new[] { new { lectioId = LinkedId, className } } }),
                _ when path == $"students/{LinkedId}/studieplan" => Json(new { className, schoolPeriods = Array.Empty<object>() }),
                _ => new(HttpStatusCode.NotFound)
            };
        }

        private static HttpResponseMessage Json(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
    }
}
