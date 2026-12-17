using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Mercantec.Tech.Web.Tests;

public sealed class ProjectMediaUiTests
{
    [Fact]
    public async Task ChoosingAnAssignmentPreservesThePlayerAndNeverShowsOtherMembersRewards()
    {
        using var api = new Fixture();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<ProjectMediaPanel>(p => p.Add(v => v.ProjectId, api.Project).Add(v => v.HoldId, api.Hold)
            .Add(v => v.GroupName, "Modige ugler"));
        page.WaitForAssertion(() => Assert.Contains("tidligere.mp4", page.Find("video").GetAttribute("src")));
        Assert.Equal("Video godkendt", page.Find(".receipt h4").TextContent.Trim());
        Assert.Contains("Afventer kontotilknytning", page.Find(".receipt").TextContent);
        Assert.DoesNotContain("XP", page.Markup);
        Assert.DoesNotContain("guld", page.Markup);
        Assert.DoesNotContain("Vis spillet", page.Find(".receipt").TextContent);
        Assert.Empty(page.FindAll("a[href*='/quests/']"));
        Assert.Equal("Spillet starter", page.Find("img").GetAttribute("alt"));
        Assert.Empty(page.FindAll(".project-art"));

        var input = page.FindComponents<InputFile>()[0];
        input.UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], "demo.mp4", null, "video/mp4"));
        page.WaitForAssertion(() => Assert.True(page.Find(".presentation button.action").HasAttribute("disabled")));
        page.Find(".presentation .upload select").Change(api.Quest.ToString());
        Assert.Empty(page.FindAll(".reward"));
        Assert.Contains("Vælg aflevering", page.Find(".presentation .upload select").TextContent);
        Assert.Contains("Fristen er passeret", page.Find(".deadline").TextContent);
        page.Find(".presentation button.action").Click();
        page.WaitForAssertion(() => Assert.Contains("Kontrollér filtypen", page.Find(".upload [role='alert']").TextContent));
        Assert.Contains("tidligere.mp4", page.Find("video").GetAttribute("src"));
        Assert.Equal(api.Quest.ToString(), api.SelectedQuest);
        Assert.Equal("Prøv igen", page.Find(".presentation button.action").TextContent.Trim());
    }

    [Fact]
    public async Task Teacher_upload_shows_the_consequence_and_omits_even_an_existing_quest()
    {
        using var api = new Fixture { Teacher = true };
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<ProjectMediaPanel>(p => p.Add(v => v.ProjectId, api.Project)
            .Add(v => v.HoldId, api.Hold).Add(v => v.CanManage, true));
        Assert.Contains("ingen belønning", page.WaitForElement(".presentation").TextContent);
        Assert.Empty(page.FindAll(".presentation .upload select"));
        var input = Assert.Single(page.FindComponents<InputFile>());
        input.UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], "demo.mp4", null, "video/mp4"));
        page.WaitForElement(".presentation button.action").Click();
        page.WaitForAssertion(() => Assert.True(api.Sent));
        Assert.Null(api.SelectedQuest);
    }

    [Fact]
    public async Task PreviewSelectsOnlyUnambiguousReposAndGitIsASeparateLaterAction()
    {
        using var api = new Fixture();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<ProjectImportPanel>(p => p.Add(v => v.HoldId, api.Hold));
        Assert.Empty(api.Imports);
        page.Find(".intro button").Click();
        page.WaitForAssertion(() => Assert.Equal(3, page.FindAll(".group").Count));
        Assert.Contains("Game Design", page.Markup);
        Assert.Empty(page.FindAll(".activation"));
        Assert.Empty(api.Imports);
        page.Find("fieldset button.secondary").Click();
        Assert.Contains("1 valgt forbindelse", page.Find(".consequence").TextContent);
        page.FindAll(".repository select")[1].Change(api.SecondRepo.ToString());
        page.Find(".consequence button").Click();
        page.WaitForAssertion(() => Assert.NotNull(page.Find(".activation input")));
        var first = Assert.Single(api.Imports);
        Assert.Equal(2, first.Repositories.Count);
        Assert.Equal(api.SecondRepo, first.Repositories[api.Pair]);
        Assert.Empty(first.EnableGit);

        page.Find(".activation input").Change(true);
        page.Find(".activation button").Click();
        page.WaitForAssertion(() => Assert.Equal(2, api.Imports.Count));
        Assert.Empty(api.Imports[1].Repositories);
        Assert.Equal(api.Solo, Assert.Single(api.Imports[1].EnableGit));
    }

    private sealed class Fixture : HttpMessageHandler
    {
        internal readonly Guid Project = Guid.NewGuid(), Quest = Guid.NewGuid(), Hold = Guid.NewGuid();
        internal readonly Guid SecondRepo = Guid.NewGuid(), Pair = Guid.NewGuid(), Solo = Guid.NewGuid();
        internal readonly List<ProjectImportSelection> Imports = [];
        internal bool Teacher { get; init; }
        internal bool Sent;
        internal string? SelectedQuest;
        private readonly Guid video = Guid.NewGuid(), cover = Guid.NewGuid(), firstRepo = Guid.NewGuid();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == $"/api/group-projects/hold/{Hold}/import")
            {
                if (request.Method == HttpMethod.Post)
                {
                    Imports.Add((await request.Content!.ReadFromJsonAsync<ProjectImportSelection>(ct))!);
                    return new(HttpStatusCode.NoContent);
                }
                var created = Imports.Count > 0;
                return Json(new ProjectImportPreview(
                [
                    new(Project, "Gruppe 1", false, created, 2, 1, created ? 10 : null, [new(firstRepo, "spil", 10)], false),
                    new(Pair, "Gruppe 2", false, created, 2, 2, created ? 12 : null,
                        [new(Guid.NewGuid(), "arkiv", 11), new(SecondRepo, "spil2", 12)], false),
                    new(Solo, "Noor", false, created, 1, 0, null, [], created && Imports.Count == 1)
                ], ["Spil"], 3, Imports.Count));
            }
            if (path == $"/api/projects/group/{Project}/media")
            {
                if (request.Method == HttpMethod.Post)
                {
                    var form = Assert.IsType<MultipartFormDataContent>(request.Content);
                    var quest = form.SingleOrDefault(part => part.Headers.ContentDisposition!.Name!.Trim('"') == "questId");
                    SelectedQuest = quest == null ? null : await quest.ReadAsStringAsync(ct);
                    Sent = true;
                    return new(HttpStatusCode.BadRequest) { Content = JsonContent.Create(new { error = "invalid_project_media" }) };
                }
                var now = DateTimeOffset.UtcNow;
                var rule = new ProjectVideoRule(Quest, "Vis spillet", now.AddMinutes(-1), 85, 30, null, null, null, "hold", true, true);
                return Json(new ProjectMediaView(!Teacher, [rule with { QuestId = Guid.NewGuid() }, rule],
                [
                    new(video, "video", "Spil", 1, "Maja", now, Guid.NewGuid(), Guid.NewGuid(), rule, "approved", now,
                        [new("Maja", false, 85, 30, false), new("Ali", true, 0, 0, false)], []),
                    new(cover, "image", "Spillet starter", 1, "Ali", now, null, null, null, null, null, [], [])
                ], [], CanUploadVideo: true));
            }
            if (path == $"/api/files/{video}/preview") return Json(new FilePreview(video, "tidligere.mp4", "video/mp4", 100, "video",
                "/tidligere.mp4", "/download", null, DateTimeOffset.UtcNow.AddMinutes(5)));
            if (path == $"/api/files/{cover}/preview") return Json(new FilePreview(cover, "projekt.webp", "image/webp", 100, "image",
                "/projekt.webp", "/download", null, DateTimeOffset.UtcNow.AddMinutes(5)));
            return new(HttpStatusCode.NotFound);
        }
        private static HttpResponseMessage Json<T>(T data) => new(HttpStatusCode.OK) { Content = JsonContent.Create(data) };
    }
}
