using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;

namespace Mercantec.Tech.Web.Tests;

public sealed class ProjectGitUiTests
{
    [Fact]
    public void Readme_preview_never_inserts_raw_html_scripts_or_remote_tracking_images()
    {
        var preview = ProjectReadmeMarkdown.Render("# Titel\n\n<script>alert(1)</script>\n\n![x](https://bad.example/x)\n\n[klik](javascript:alert(2))").Value;
        Assert.Contains("<h1>Titel</h1>", preview);
        Assert.DoesNotContain("<script", preview);
        Assert.DoesNotContain("<img", preview);
        Assert.DoesNotContain("href=\"javascript:", preview);
    }

    [Fact]
    public void Merge_preserves_unrelated_changes_and_marks_overlapping_edits_for_review()
    {
        const string source = "intro\ntekst\nslut";
        Assert.Equal("nyt\ntekst\nny slutning", ProjectReadmeMerge.Merge(source, "nyt\ntekst\nslut", "intro\ntekst\nny slutning"));
        var result = ProjectReadmeMerge.Merge(source, "intro\nGitHub tekst\nslut", "intro\nLUP tekst\nslut");
        Assert.Equal("intro\n<<<<<<< GitHub\nGitHub tekst\n=======\nLUP tekst\n>>>>>>> Min kladde\nslut", result);
    }

    [Fact]
    public async Task Readme_keeps_the_unsaved_draft_when_GitHub_has_changed_and_requires_an_explicit_decision()
    {
        using var api = new Transport(req =>
        {
            var write = req.Method == HttpMethod.Put;
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new ProjectReadme(write ? "conflict" : "synced", "main", write ? "b" : "a",
                    write ? "Ali" : "Projekt", null, null, null, null, null))
            };
        });
        await using var ctx = await LearningUiTestContext.CreateAsync(api);
        var page = ctx.Render<ProjectReadmeEditor>(p => p.Add(x => x.ProjectId, Guid.NewGuid())
            .Add(x => x.RepositoryUrl, "https://github.com/skole/projekt").Add(x => x.CanEdit, true));
        page.FindAll("button").Single(b => b.TextContent.Trim() == "Redigér README").Click();
        page.Find("textarea").Input("Maja");
        page.FindAll("button").Single(b => b.TextContent.Trim() == "Gem på GitHub").Click();
        page.WaitForAssertion(() => Assert.Contains("Konflikt", page.Markup));
        Assert.Contains("Maja", page.Markup);
        Assert.Contains("Ali", page.Markup);
        page.FindAll("button").Single(b => b.TextContent == "Flet tekster").Click();
        Assert.True(page.FindAll("button").Single(b => b.TextContent.Trim() == "Gem på GitHub").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Public_repo_can_be_read_while_the_student_waits_for_write_access()
    {
        const string url = "https://github.com/Mercantec-GHC/spil-ravne";
        var state = new ProjectGitState("access", null, "Mercantec-GHC/spil-ravne", url, "main", null,
            true, [], 1, [new("Elev", "unlinked", true)], true, IsPublic: true);
        using var api = new Transport(req =>
        {
            object body = req.RequestUri!.AbsolutePath.EndsWith("/readme")
                ? new ProjectReadme("missing", "main", null, null, null, null, null, null, null) : state;
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
        });
        await using var ctx = await LearningUiTestContext.CreateAsync(api);
        var page = ctx.Render<ProjectGitPanel>(p => p.Add(x => x.ProjectId, Guid.NewGuid()));
        page.WaitForAssertion(() => Assert.Contains("Tjek skriveadgang", page.Markup));
        Assert.Contains("Afventer skriveadgang", page.Markup);
        Assert.NotEmpty(page.FindAll($"a[href='{url}']"));
    }

    [Fact]
    public async Task Template_selection_requires_confirmation_and_sends_only_the_selected_allowed_option()
    {
        ChooseProjectRepository? chosen = null;
        var state = new ProjectGitState("choice", null, null, null, null, null, true,
            [new("school/starter", "HTML og CSS", ["index.html", "style.css"])], 4, [], true, IsPublic: true);
        using var api = new Transport(req =>
        {
            if (req.Method == HttpMethod.Post)
            {
                Assert.EndsWith("/choose", req.RequestUri!.AbsolutePath);
                chosen = req.Content!.ReadFromJsonAsync<ChooseProjectRepository>().GetAwaiter().GetResult();
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(state with { Status = "provisioning", Template = chosen!.Template }) };
            }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(state) };
        });
        await using var ctx = await LearningUiTestContext.CreateAsync(api);
        var page = ctx.Render<ProjectGitPanel>(p => p.Add(x => x.ProjectId, Guid.NewGuid()));
        Assert.Contains("Standardrepo", page.Markup);
        Assert.Contains("Offentligt repo", page.Find(".repo-visibility").TextContent);
        Assert.Contains("offentligt repo", page.Find("button.action").TextContent);
        Assert.Contains("index.html", page.Markup);
        Assert.True(page.Find("button.action").HasAttribute("disabled"));
        page.FindAll("input[type=radio]")[1].Change("on");
        Assert.Null(chosen);
        page.Find("button.action").Click();
        page.WaitForAssertion(() => Assert.Equal(new ChooseProjectRepository("school/starter", 4), chosen));
        Assert.Empty(page.FindAll("input[type=radio]"));
    }

    [Theory]
    [InlineData(147827278, true)]
    [InlineData(99, false)]
    public async Task Teacher_connection_uses_fixed_organization_and_rejects_mismatched_response(long githubId, bool accepted)
    {
        BindClassroomOrganization? sent = null;
        using var api = new Transport(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            object result;
            if (path.EndsWith("/organizations") && req.Method == HttpMethod.Post)
            {
                sent = req.Content!.ReadFromJsonAsync<BindClassroomOrganization>().GetAwaiter().GetResult();
                result = new GitHubClassroomOrganization(Guid.NewGuid(), "Mercantec-GHC", GitHubOrganizationId: githubId);
            }
            else if (path.EndsWith("/organizations")) result = Array.Empty<GitHubClassroomOrganization>();
            else if (path.EndsWith("/me/github/sync")) result = new GitHubProfileState([new(17, "teacher", null, DateTimeOffset.UtcNow, null)]);
            else if (path.EndsWith("/templates")) result = Array.Empty<string>();
            else result = new SaveProjectGitPolicy(Guid.Empty, true, []);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(result) };
        });
        await using var ctx = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = ctx.Render<ProjectGitSettings>(p => p.Add(x => x.HoldId, Guid.NewGuid()));
        Assert.Contains("afventer adgang", page.Markup);
        page.FindAll("button").Single(b => b.TextContent == "Tilslut din GitHub-konto").Click();
        var token = Assert.Single(page.FindAll("input"));
        Assert.Equal("password", token.GetAttribute("type"));
        token.Change("test-only");
        page.FindAll("button").Single(b => b.TextContent == "Bekræft og gem").Click();
        page.WaitForAssertion(() => Assert.NotNull(sent));
        Assert.Equal("Mercantec-GHC", sent!.Organization);
        Assert.Equal(17, sent.GitHubId);
        Assert.DoesNotContain("test-only", page.Markup);
        Assert.Equal(accepted, page.FindAll(".subject-name").Any());
        Assert.Equal(!accepted, page.FindAll("[role=alert]").Any());
    }

    [Fact]
    public async Task Managed_access_saves_only_approved_templates_and_can_switch_to_personal_access()
    {
        var org = Guid.NewGuid();
        var loads = 0;
        var policy = new SaveProjectGitPolicy(Guid.Empty, true, ["school/private"], 5, SubjectName: "Web", ManagedGit: true,
            ManagedTemplates: ["school/starter"]);
        SaveProjectGitPolicy? saved = null;
        using var api = new Transport(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            object result;
            if (path.EndsWith("/organizations")) result = new[] { new GitHubClassroomOrganization(org, "Mercantec-GHC", GitHubOrganizationId: 147827278) };
            else if (path.EndsWith("/templates"))
            {
                Assert.Contains(org.ToString(), req.RequestUri.Query);
                Assert.Contains("publicOnly=true", req.RequestUri.Query);
                loads++;
                result = new[] { "school/starter", "school/sample" };
            }
            else if (req.Method == HttpMethod.Put)
            {
                saved = req.Content!.ReadFromJsonAsync<SaveProjectGitPolicy>().GetAwaiter().GetResult();
                result = saved! with { Version = 6, ManagedGit = true, ManagedTemplates = policy.ManagedTemplates };
            }
            else result = policy;
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(result) };
        });
        await using var ctx = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = ctx.Render<ProjectGitSettings>(p => p.Add(x => x.HoldId, Guid.NewGuid()));
        Assert.Equal("Web", page.WaitForElement(".subject-name").GetAttribute("value"));
        Assert.Equal(0, loads);
        Assert.Contains("school/starter", page.Markup);
        Assert.DoesNotContain("school/private", page.Markup);
        Assert.Empty(page.FindAll("details"));
        page.Find(".subject-name").Change("  Spil  ");
        page.FindAll("input[type=checkbox]")[1].Change(true);
        page.FindAll("button").Single(b => b.TextContent == "Gem Git-indstillinger").Click();
        page.WaitForAssertion(() => Assert.NotNull(saved));
        Assert.Equal(Guid.Empty, saved!.BindingId);
        Assert.Equal("Spil", saved.SubjectName);
        Assert.Equal("school/starter", Assert.Single(saved.Templates));
        page.Find(".git-access").Change(org.ToString());
        page.WaitForElement("details");
        Assert.Equal(1, loads);
        Assert.Contains("school/sample", page.Markup);
        page.FindAll("button").Single(b => b.TextContent == "Gem Git-indstillinger").Click();
        page.WaitForAssertion(() => Assert.Equal(org, saved!.BindingId));
    }

    [Fact]
    public async Task Teacher_sees_suggested_templates_from_the_hold_guide_and_can_offer_them_with_a_new_connection()
    {
        var org = Guid.NewGuid();
        SaveProjectGitPolicy? saved = null;
        using var api = new Transport(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            object result;
            if (path.EndsWith("/organizations")) result = new[] {
                new GitHubClassroomOrganization(Guid.NewGuid(), "school", GitHubOrganizationId: 147827278),
                new GitHubClassroomOrganization(Guid.NewGuid(), "Mercantec-GHC", GitHubOrganizationId: 99),
                new GitHubClassroomOrganization(org, "Mercantec-GHC", GitHubOrganizationId: 147827278) };
            else if (path.EndsWith("/templates")) result = new[] { "school/starter", "school/sample" };
            else if (req.Method == HttpMethod.Put)
            {
                saved = req.Content!.ReadFromJsonAsync<SaveProjectGitPolicy>().GetAwaiter().GetResult();
                result = saved! with { Version = 1 };
            }
            else result = new SaveProjectGitPolicy(Guid.Empty, true, ["school/starter"]);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(result) };
        });
        await using var ctx = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = ctx.Render<ProjectGitSettings>(p => p.Add(x => x.HoldId, Guid.NewGuid()));
        Assert.Empty(page.FindAll(".git-access"));
        Assert.Equal(ProjectGitDefaults.PublicRepositoriesUrl, page.Find("a").GetAttribute("href"));
        Assert.Contains("Nye repos er offentlige", page.Find(".repo-visibility").TextContent);
        page.FindAll("button").Single(b => b.TextContent == "Gem Git-indstillinger").Click();
        page.WaitForAssertion(() => Assert.NotNull(saved));
        Assert.Equal(org, saved!.BindingId);
        Assert.Equal("school/starter", Assert.Single(saved.Templates));
        Assert.True(saved.AllowEmpty);
    }

    [Fact]
    public async Task Creating_a_template_discloses_publication_and_sends_explicit_public_intent()
    {
        var org = Guid.NewGuid();
        CreateProjectTemplate? posted = null;
        using var api = new Transport(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            object result;
            if (path.EndsWith("/organizations")) result = new[] { new GitHubClassroomOrganization(org, "Mercantec-GHC", GitHubOrganizationId: 147827278) };
            else if (path.EndsWith("/templates")) result = Array.Empty<string>();
            else if (req.Method == HttpMethod.Post)
            {
                Assert.EndsWith($"/project-templates/{org}", path);
                posted = req.Content!.ReadFromJsonAsync<CreateProjectTemplate>().GetAwaiter().GetResult();
                result = new ProjectGitTemplate("Mercantec-GHC/start", null, []);
            }
            else result = new SaveProjectGitPolicy(org, true, []);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(result) };
        });
        await using var ctx = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = ctx.Render<ProjectGitSettings>(p => p.Add(x => x.HoldId, Guid.NewGuid()));
        Assert.Contains("offentlig skabelon", page.WaitForElement("details summary").TextContent);
        Assert.Contains("Alle kan se", page.Find("details .repo-visibility").TextContent);
        page.Find("details input").Change("start");
        Assert.Null(posted);
        page.Find("details button.action").Click();
        page.WaitForAssertion(() => Assert.True(posted?.PublishPublicly));
        Assert.Equal("start", posted!.Name);
    }

    private sealed class Transport(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
