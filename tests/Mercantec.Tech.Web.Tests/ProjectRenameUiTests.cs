using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;
using Mercantec.Tech.Web.Pages;

namespace Mercantec.Tech.Web.Tests;

public sealed class ProjectRenameUiTests
{
    [Fact]
    public async Task Changing_group_and_repo_independently_preserves_a_readme_draft_and_updates_links()
    {
        using var api = new Fixture();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<GroupProjectPage>(p => p.Add(x => x.Id, api.Id).Add(x => x.Section, "git"));
        void Click(string text) => page.FindAll("button").Single(b => b.TextContent.Trim() == text).Click();

        page.WaitForAssertion(() => Assert.Contains("Redigér README", page.Markup));
        Assert.Contains("Offentligt repo", page.Find(".repo-visibility").TextContent);
        Click("Redigér README");
        Assert.Contains("Din tekst bliver offentlig", page.Find("[aria-label='Projektets README'] .repo-visibility").TextContent);
        Assert.Contains("Udgiv README på GitHub", page.Markup);
        Assert.Contains("Opret offentligt ændringsforslag", page.Markup);
        page.Find(".editor textarea").Input("Ugemt tekst");
        Click("Redigér projekt");
        page.Find(".project-names input").Input("Ugler");
        Assert.Equal("Spil · Ugler", page.FindAll(".project-names input")[1].GetAttribute("value"));
        page.FindAll(".project-names input")[1].Input("Arkaden");
        page.Find(".project-names input").Input("Ravne");
        page.Find("form.edit").Submit();
        page.WaitForAssertion(() => Assert.Equal("Arkaden", page.Find("h1").TextContent.Trim()));
        Assert.Contains("Ravne", page.Find(".crumbs").TextContent);
        Assert.Equal(5, api.Group?.GroupVersion);
        Assert.Null(api.Repo);
        Assert.Contains("Ugemt tekst", page.Find(".editor .markdown").TextContent);

        Click("Omdøb repo");
        Assert.True(page.Find("form.rename button.action").HasAttribute("disabled"));
        page.Find("form.rename input").Input("en anden/sti");
        Assert.True(page.Find("form.rename button.action").HasAttribute("disabled"));
        page.Find("form.rename input").Input("spil-ravne");
        page.Find("form.rename").Submit();
        page.WaitForAssertion(() => Assert.Contains("Repository omdøbt", page.Markup));
        Assert.Equal(new RenameProjectRepository("spil-ravne", "Mercantec-GHC/spil-solo"), api.Repo);
        Assert.Contains("https://github.com/Mercantec-GHC/spil-ravne/blob/main/README.md", page.Markup);
        Assert.Equal("https://github.com/Mercantec-GHC/spil-ravne/blob/main/spil%20%231.zip",
            page.WaitForElement(".git-files a.entry").GetAttribute("href"));
        Assert.Contains("Ugemt tekst", page.Find(".editor .markdown").TextContent);
        Assert.Equal("Arkaden", page.Find("h1").TextContent.Trim());
        Assert.Contains("Ravne", page.Find(".crumbs").TextContent);
    }

    [Fact]
    public async Task Banner_follows_the_saved_group_name_independently_of_the_project_title()
    {
        using var api = new Fixture();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<GroupProjectPage>(p => p.Add(x => x.Id, api.Id).Add(x => x.Section, "git"));
        void Rename(string name)
        {
            page.Find(".intro .edit-project").Click();
            page.FindAll(".project-names input")[1].Input("Arkaden");
            page.Find(".project-names input").Input(name);
            page.Find("form.edit").Submit();
            page.WaitForAssertion(() => Assert.Contains(name, page.Find(".crumbs").TextContent));
            Assert.Equal("Arkaden", page.Find("h1").TextContent);
        }

        page.WaitForElement(".intro .edit-project");
        Rename("Modige ugler");
        Assert.EndsWith("/mascot-02.webp", page.Find(".intro .mascot").GetAttribute("src"));
        Assert.Equal("Tilføj billede", page.Find(".intro.illustrated .cover-label").TextContent);
        Assert.Equal($"/projects/group/{api.Id}/video?image=true", page.Find(".intro.illustrated .cover").GetAttribute("href"));
        Rename("DiscoRobotterne");
        Assert.EndsWith("/mascot-33.webp", page.Find(".intro .mascot").GetAttribute("src"));
        Rename("Kodeklubben");
        Assert.Empty(page.FindAll(".intro .project-art"));
    }

    [Fact]
    public async Task Imported_repositories_have_no_rename_action()
    {
        using var api = new Fixture { CanRename = false };
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<ProjectGitPanel>(p => p.Add(x => x.ProjectId, api.Id).Add(x => x.CanManage, true));
        page.WaitForAssertion(() => Assert.Contains("Mercantec-GHC/spil-solo", page.Markup));
        Assert.DoesNotContain("Omdøb repo", page.Markup);
        Assert.Contains("Privat repo", page.Find(".repo-visibility").TextContent);
        page.FindAll("button").Single(button => button.TextContent.Trim() == "Redigér README").Click();
        Assert.Empty(page.FindAll("[aria-label='Projektets README'] .repo-visibility"));
        Assert.Contains("Gem på GitHub", page.Markup);
    }

    private sealed class Fixture : HttpMessageHandler
    {
        internal readonly Guid Id = Guid.NewGuid();
        internal EditGroupProject? Group;
        internal RenameProjectRepository? Repo;
        internal bool CanRename = true;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path == $"/api/group-projects/{Id}")
            {
                if (req.Method == HttpMethod.Put)
                {
                    Group = await req.Content!.ReadFromJsonAsync<EditGroupProject>(ct);
                    return new(HttpStatusCode.NoContent);
                }
                return Ok(new ProjectCard(Id, Id, Id, "Spil", "H2", "Spil", Group?.GroupName ?? "Solo", "Holdet",
                    Group?.Title ?? "Spil · Solo", "", "", null, null, 2, false, true, ["Ida"], [], [], null, 0,
                    1, "ready", "synced", false, [], false, false, false, GroupVersion: 5, GroupTitlePattern: "Spil · {gruppe}"));
            }
            if (path.EndsWith("/files"))
                return Ok(new ProjectGitDirectory("main", "", [new("spil #1.zip", "file", ProjectGitFile.MaxBytes + 1)]));
            if (path.EndsWith("/readme"))
                return Ok(new ProjectReadme("synced", "main", "abc", "Gemte ord", null, null, null, null, null));
            if (req.Method == HttpMethod.Put)
            {
                Assert.Equal($"/api/github-classroom/projects/{Id}/name", path);
                Repo = await req.Content!.ReadFromJsonAsync<RenameProjectRepository>(ct);
            }
            var name = "Mercantec-GHC/" + (Repo?.Name ?? "spil-solo");
            return Ok(new ProjectGitState("ready", null, name, $"https://github.com/{name}", "main",
                null, true, [], 1, [], true, CanRename, IsPublic: CanRename));
        }

        private static HttpResponseMessage Ok(object dto) => new(HttpStatusCode.OK) { Content = JsonContent.Create(dto) };
    }
}
