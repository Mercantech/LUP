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
    public async Task Template_selection_requires_confirmation_and_sends_only_the_selected_allowed_option()
    {
        ChooseProjectRepository? chosen = null;
        var state = new ProjectGitState("choice", null, null, null, null, null, true,
            [new("school/starter", "HTML og CSS", ["index.html", "style.css"])], 4, [], true);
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
        Assert.Contains("index.html", page.Markup);
        Assert.True(page.Find("button.action").HasAttribute("disabled"));
        page.FindAll("input[type=radio]")[1].Change("on");
        Assert.Null(chosen);
        page.Find("button.action").Click();
        page.WaitForAssertion(() => Assert.Equal(new ChooseProjectRepository("school/starter", 4), chosen));
        Assert.Empty(page.FindAll("input[type=radio]"));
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
            if (path.EndsWith("/organizations")) result = new[] { new GitHubClassroomOrganization(org, "school") };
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
        page.FindAll("button").Single(b => b.TextContent == "Gem Git-indstillinger").Click();
        page.WaitForAssertion(() => Assert.NotNull(saved));
        Assert.Equal(org, saved!.BindingId);
        Assert.Equal("school/starter", Assert.Single(saved.Templates));
        Assert.True(saved.AllowEmpty);
    }

    private sealed class Transport(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
