using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Classroom;
using Mercantec.Tech.Web.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class GitHubClassroomUiTests
{
    private static readonly Guid Hold = Guid.NewGuid(), QuestId = Guid.NewGuid(), Org = Guid.NewGuid(), Group = Guid.NewGuid(), Draft = Guid.NewGuid();
    private static readonly QuestView Quest = new(QuestId, Hold, "Byg et API", "Opgave", "group", true, null, true);
    private static GitHubClassroomAssignment Assignment(bool teacher = false) =>
        new(QuestId, Hold, Quest.Title, "group", teacher, Org, "skole", "skole/starter", true, "token", null,
            null, true, "byg-et-api", 3, true, false);
    private static GitHubProfileState Profile() => new([new(19, "elev", null, DateTimeOffset.UtcNow, null), new(20, "arbejde", null, DateTimeOffset.UtcNow, null)]);
    private static HttpResponseMessage Json(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
    private static GitHubClassroomEnrollment Enrollment() => new(Guid.NewGuid(), 20, Group, "active", null, "skole/hold-1", "https://github.com/skole/hold-1", Draft);

    [Fact]
    public async Task Cv_suggestion_changes_existing_contribution_only_when_accepted()
    {
        var text = "Min oprindelige beskrivelse";
        using var api = new Transport(req =>
        {
            Assert.EndsWith($"/workspaces/{Draft}/cv-contribution", req.RequestUri!.AbsolutePath);
            return Json(new CvContributionSuggestion("Jeg arbejdede med test."));
        });
        await using var ctx = await LearningUiTestContext.CreateAsync(api);
        var page = ctx.Render<Mercantec.Tech.Web.Components.CvGitHubSuggestion>(p => p.Add(c => c.WorkspaceId, Draft)
            .Add(c => c.HasContribution, true).Add(c => c.OnAccept, (string value) => { text = value; }));
        page.Find("button").Click();
        page.WaitForAssertion(() => Assert.Contains("Jeg arbejdede med test.", page.Markup));
        Assert.Equal("Min oprindelige beskrivelse", text);
        page.FindAll("button").Single(b => b.TextContent == "Kassér forslag").Click();
        Assert.Equal("Min oprindelige beskrivelse", text);
        page.Find("button").Click();
        page.WaitForElement("button:nth-of-type(2)");
        page.FindAll("button").Single(b => b.TextContent == "Erstat min bidragstekst").Click();
        Assert.Equal("Jeg arbejdede med test.", text);
    }

    [Fact]
    public async Task GuestInvitationPreservesDestinationWithoutLoadingPrivateData()
    {
        using var api = new Transport(_ => throw new InvalidOperationException("Gæster læser ingen GitHub-data."));
        await using var ctx = await LearningUiTestContext.CreateAsync(api);
        await ctx.Auth.LogoutLocalAsync();
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo("/github/invite/byg-et-api");
        var page = ctx.Render<GitHubClassroom>(p => p.Add(x => x.Token, "byg-et-api"));
        Assert.Contains("returnUrl=%2Fgithub%2Finvite%2Fbyg-et-api", page.Find("a").GetAttribute("href"));
    }

    [Fact]
    public async Task PreviewCannotOpenGitHubOrAcceptForTheStudent()
    {
        using var api = new Transport(_ => throw new InvalidOperationException("Preview læser ingen GitHub-data."));
        await using var ctx = await LearningUiTestContext.CreateAsync(api, teacher: true, preview: true);
        var page = ctx.Render<GitHubClassroom>(p => p.Add(x => x.Token, "byg-et-api"));
        Assert.Contains("Afslut elevvisning", page.Find("button").TextContent);
        Assert.Empty(page.FindAll("form"));
    }

    [Theory]
    [InlineData("new")]
    [InlineData("join")]
    public async Task InviteUsesChosenVerifiedAccountAndGroupAndOpensExistingDraft(string method)
    {
        HttpRequestMessage? mutation = null;
        string? body = null;
        using var api = new Transport(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path.EndsWith("/invite/byg-et-api")) return Json(Assignment());
            if (path.EndsWith("/me/github/sync")) return Json(Profile());
            if (path == $"/api/quests/{QuestId}") return Json(Quest);
            if (path == "/api/groups") return Json(Array.Empty<LearningGroupView>());
            if (path.EndsWith($"/quests/{QuestId}/groups") && req.Method == HttpMethod.Get)
                return Json(new GitHubClassroomGroup[] { new(Group, "Makkerpar", 2, [new("Maja", "maja-test", 30)]) });
            if (req.Method != HttpMethod.Post) throw new InvalidOperationException(path);
            mutation = req; body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return Json(Assignment() with { Enrollment = Enrollment() });
        });
        await using var ctx = await LearningUiTestContext.CreateAsync(api);
        var page = ctx.Render<ClassroomDestination>(p => p.Add(x => x.Token, "byg-et-api"));
        page.FindAll("select")[0].Change("20");
        page.FindAll("select")[1].Change(method == "new" ? "new" : $"join:{Group}");
        Assert.Contains("offentlige", page.Find(".repo-visibility").TextContent);
        if (method == "join") Assert.Contains("maja-test", page.Find("a[href='https://github.com/maja-test']").TextContent);
        if (method == "new")
        {
            var name = page.Find("input").GetAttribute("value");
            Assert.False(string.IsNullOrWhiteSpace(name));
            page.FindAll("button").Single(button => button.TextContent.Contains("Nyt navn")).Click();
            Assert.NotEqual(name, page.Find("input").GetAttribute("value"));
            page.Find("input").Change("Nyt par");
        }
        page.Find("form").Submit();
        page.WaitForAssertion(() => Assert.NotNull(page.Find("a[href='https://github.com/skole/hold-1']")));
        Assert.Equal(method == "new" ? $"/api/github-classroom/quests/{QuestId}/groups" : $"/api/github-classroom/quests/{QuestId}/groups/{Group}/join",
            mutation!.RequestUri!.AbsolutePath);
        Assert.Contains("\"gitHubId\":20", body!, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(page.Find("a[href='https://github.com/notifications']"));
        if (method == "new") Assert.Contains("Nyt par", body);
        Assert.Contains(page.FindAll("a"), a => a.GetAttribute("href")!.Contains($"submission={Draft}"));
    }

    [Fact]
    public async Task TeacherConfiguresQuestAndCanShareItsLocalInvitationAsQr()
    {
        SaveGitHubClassroomAssignment? saved = null;
        using var api = new Transport(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (req.Method == HttpMethod.Put)
            {
                saved = req.Content!.ReadFromJsonAsync<SaveGitHubClassroomAssignment>().GetAwaiter().GetResult();
                return Json(Assignment(true) with { Slug = saved!.Slug!, IsPrivate = saved.IsPrivate });
            }
            if (path.EndsWith($"/quests/{QuestId}")) return new(HttpStatusCode.NoContent);
            if (path.EndsWith("/organizations")) return Json(new GitHubClassroomOrganization[] {
                new(Guid.NewGuid(), "skole"), new(Org, "Mercantec-GHC", GitHubOrganizationId: 147827278) });
            if (path.EndsWith("/rosters")) return Json(Array.Empty<ClassroomRosterSummary>());
            if (path.EndsWith("/templates"))
            {
                Assert.Contains("publicOnly=true", req.RequestUri.Query);
                return Json(new[] { "skole/starter" });
            }
            throw new InvalidOperationException(path);
        });
        await using var ctx = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = ctx.Render<ClassroomQuest>(p => p.Add(x => x.Quest, Quest).Add(x => x.CanManage, true)
            .Add(x => x.SubmissionHref, id => $"/afleveringer?submission={id}").Add(x => x.HoldHref, "/holds/1?view=github"));
        page.Find("button").Click();
        Assert.Empty(page.FindAll("option[value=private]"));
        Assert.Contains("offentlige", page.Find(".repo-visibility").TextContent);
        page.Find("input[list]").Change("skole/starter");
        page.Find("input[maxlength='60']").Change("min-klasse");
        page.Find("form").Submit();
        page.WaitForAssertion(() => Assert.Equal("skole/starter", saved?.TemplateFullName));
        Assert.Equal(Org, saved!.OrganizationId);
        Assert.False(saved.IsPrivate);
        Assert.EndsWith("/github/invite/min-klasse", page.Find("input[readonly]").GetAttribute("value"));
        page.FindAll("button").Single(b => b.TextContent.Contains("Vis QR")).Click();
        Assert.StartsWith("data:image/png;base64,", page.Find("img").GetAttribute("src"));
    }

    [Theory]
    [InlineData("individual", false)]
    [InlineData("either", true)]
    public async Task PrivateAssignmentOptionOnlyAppliesToIndividuals(string mode, bool publicTemplatesOnly)
    {
        SaveGitHubClassroomAssignment? saved = null;
        using var api = new Transport(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (req.Method == HttpMethod.Put)
            {
                saved = req.Content!.ReadFromJsonAsync<SaveGitHubClassroomAssignment>().GetAwaiter().GetResult();
                return Json(Assignment(true) with { SubmissionMode = mode, IsPrivate = saved!.IsPrivate });
            }
            if (path.EndsWith("/organizations")) return Json(new GitHubClassroomOrganization[] { new(Org, "skole") });
            if (path.EndsWith("/rosters")) return Json(Array.Empty<ClassroomRosterSummary>());
            Assert.EndsWith("/templates", path);
            Assert.Equal(publicTemplatesOnly, req.RequestUri.Query.Contains("publicOnly=true"));
            return Json(Array.Empty<string>());
        });
        await using var ctx = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = ctx.Render<ClassroomAssignmentEditor>(p => p.Add(x => x.Quest, Quest with { SubmissionMode = mode }));
        Assert.NotNull(page.Find("option[value=private]"));
        Assert.Equal(publicTemplatesOnly, page.FindAll(".repo-visibility").Any());
        page.Find("form").Submit();
        page.WaitForAssertion(() => Assert.True(saved?.IsPrivate));
    }

    [Fact]
    public async Task DashboardReportsIndividualCommitsAndRefreshesAfterReopen()
    {
        var enrollment = Enrollment(); var reopened = false;
        using var api = new Transport(req =>
        {
            if (req.Method == HttpMethod.Post)
            {
                Assert.EndsWith($"/reopen/{enrollment.Id}", req.RequestUri!.AbsolutePath);
                reopened = true;
                return new(HttpStatusCode.NoContent);
            }
            return Json(new GitHubClassroomDashboard(QuestId,
                [new(Guid.NewGuid(), "Testelev", Guid.NewGuid(), enrollment with { Status = reopened ? "pending" : "active" })],
                [new(Guid.NewGuid(), Group, "Makkerpar", enrollment.RepositoryFullName, enrollment.RepositoryUrl, 8,
                    DateTimeOffset.UtcNow, new Dictionary<long, int> { [20] = 5 }, false, null)]));
        });
        await using var ctx = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = ctx.Render<ClassroomDashboard>(p => p.Add(x => x.QuestId, QuestId));
        Assert.Contains(page.FindAll("td"), td => td.TextContent.Trim() == "5");
        page.Find("select").Change("idle");
        Assert.Empty(page.FindAll("a[href='https://github.com/skole/hold-1']"));
        page.FindAll("button").Single(b => b.TextContent.Contains("Genåbn")).Click();
        page.WaitForAssertion(() => Assert.Contains("genåbnet", page.Find("[role='status']").TextContent));
        Assert.True(reopened);
    }

    private sealed class Transport(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
