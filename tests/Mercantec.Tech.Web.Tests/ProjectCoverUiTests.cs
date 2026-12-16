using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Activity;
using Mercantec.Tech.Web.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class ProjectCoverUiTests
{
    [Fact]
    public async Task DescriptionIsAboveTheTabsAndCanBeReadInFullWithoutOpeningTheEditor()
    {
        using var api = new Fixture { Description = string.Join(" ", Enumerable.Repeat("Vi bygger en portal for elever.", 20)) };
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<GroupProjectPage>(p => p.Add(c => c.Id, api.Project).Add(c => c.Section, "video"));
        var summary = page.WaitForElement(".intro .project-summary .description");
        Assert.StartsWith("Vi bygger en portal", summary.TextContent);
        Assert.EndsWith("…", summary.TextContent);
        Assert.Equal($"/projects/group/{api.Project}/video?image=true", page.Find(".intro a.cover").GetAttribute("href"));
        page.Find(".project-summary .summary-link").Click();
        Assert.Equal(api.Description, page.Find(".intro .description").TextContent);
        Assert.Equal("true", page.Find(".project-summary .summary-link").GetAttribute("aria-expanded"));
        Assert.Empty(page.FindAll("form.edit"));
    }

    [Fact]
    public async Task APreviewNeedsExplicitAcceptanceAndAltTextAndDoesNotShowRewards()
    {
        using var api = new Fixture();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<GroupProjectPage>(p => p.Add(c => c.Id, api.Project).Add(c => c.Section, "video"));
        var refreshes = 0;
        context.Services.GetRequiredService<ActionCenterChanges>().Changed += () => refreshes++;
        page.WaitForElement(".image-row .generate-cover").Click();
        var preview = page.WaitForElement(".cover-proposal img");
        Assert.StartsWith("data:image/webp;base64,", preview.GetAttribute("src"));
        Assert.Contains("offentlig README", page.Find(".cover-proposal").TextContent);
        Assert.Equal(LearningUiTestContext.AccountId.ToString(), api.Subject);
        Assert.Equal("?version=4", api.Query);
        Assert.Null(api.Upload);
        Assert.Equal(0, refreshes);
        Assert.Equal("Gammelt billede", page.Find(".intro .cover img").GetAttribute("alt"));
        Assert.Empty(page.FindAll(".image-row .reward"));
        page.Find(".image-row .field input").Input("  ");
        Assert.True(page.Find(".image-row .buttons .action").HasAttribute("disabled"));
        page.Find(".image-row .field input").Input("  En blå portal mellem to øer  ");
        var accept = page.Find(".image-row .buttons .action");
        Assert.Equal("Brug projektbilledet", accept.TextContent.Trim());
        accept.Click();
        page.WaitForAssertion(() => Assert.Equal("En blå portal mellem to øer", page.Find(".intro .cover img").GetAttribute("alt")));
        Assert.Equal(Fixture.WebP, api.Upload);
        Assert.Equal(1, refreshes);
        Assert.Empty(page.FindAll(".image-row .reward"));
        Assert.DoesNotContain("Vis et billede", page.Markup);
        Assert.Empty(page.FindAll(".cover-proposal"));
    }

    [Fact]
    public async Task DiscardingTheAiPreviewKeepsTheOldImageAndEnablesManualUpload()
    {
        using var api = new Fixture { Source = "none" };
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<GroupProjectPage>(p => p.Add(c => c.Id, api.Project).Add(c => c.Section, "video"));
        page.WaitForElement(".generate-cover").Click();
        Assert.Contains("Kun projektbeskrivelsen", page.WaitForElement(".cover-proposal").TextContent);
        page.Find(".image-row .buttons .secondary").Click();
        Assert.Null(api.Upload);
        Assert.Empty(page.FindAll(".cover-proposal"));
        Assert.False(page.Find(".image-row input[type=file]").HasAttribute("disabled"));
        Assert.Equal("Gammelt billede", page.Find(".intro .cover img").GetAttribute("alt"));
    }

    [Fact]
    public async Task UnsavedDescriptionCannotBeSentToTheGeneratorAndAnEditInvalidatesTheProposal()
    {
        using var api = new Fixture();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<GroupProjectPage>(p => p.Add(c => c.Id, api.Project).Add(c => c.Section, "video"));
        page.WaitForElement(".generate-cover").Click();
        page.WaitForElement(".cover-proposal");
        page.Find(".edit-project").Click();
        page.Find(".edit textarea").Input("Ny beskrivelse");
        Assert.Empty(page.FindAll(".cover-proposal, .generate-cover"));
        Assert.Contains("Gem en projektbeskrivelse", page.Find(".cover-generation").TextContent);
        page.Find(".image-row .edit-description").Click();
        var draft = page.Find(".edit textarea");
        Assert.Equal("Ny beskrivelse", draft.GetAttribute("value") ?? draft.TextContent);
        Assert.Null(api.Upload);
    }

    [Theory]
    [InlineData(409, "Genindlæs")]
    [InlineData(429, "Grænsen")]
    [InlineData(503, "stadig vælge en fil")]
    public async Task PreviewErrorsLeaveManualUploadAvailable(int status, string message)
    {
        using var api = new Fixture { Status = (HttpStatusCode)status };
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<GroupProjectPage>(p => p.Add(c => c.Id, api.Project).Add(c => c.Section, "video"));
        page.WaitForElement(".generate-cover").Click();
        Assert.Contains(message, page.WaitForElement(".image-row [role=alert]").TextContent);
        Assert.False(page.Find(".image-row input[type=file]").HasAttribute("disabled"));
        Assert.Empty(page.FindAll(".cover-proposal"));
        Assert.Null(api.Upload);
    }

    [Fact]
    public async Task MissingDescriptionLeadsToTheDescriptionEditorWithoutBlockingManualUpload()
    {
        using var api = new Fixture { Description = "" };
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<GroupProjectPage>(p => p.Add(c => c.Id, api.Project).Add(c => c.Section, "video"));
        page.WaitForElement(".image-row .edit-description").Click();
        Assert.NotEmpty(page.FindAll(".edit textarea"));
        Assert.Empty(page.FindAll(".generate-cover"));
        Assert.False(page.Find(".image-row input[type=file]").HasAttribute("disabled"));
        Assert.Null(api.Query);
    }

    [Fact]
    public async Task TeachersCanReadTheDescriptionAndSeeTheCoverWithoutGeneratingOrSubmittingForStudents()
    {
        using var api = new Fixture { Teacher = true };
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<GroupProjectPage>(p => p.Add(c => c.Id, api.Project).Add(c => c.Section, "video"));
        Assert.Equal(api.Description, page.WaitForElement(".intro .description").TextContent);
        Assert.Equal("Gammelt billede", page.WaitForElement(".image-row img").GetAttribute("alt"));
        Assert.Empty(page.FindAll(".generate-cover, .upload"));
    }

    private sealed class Fixture : HttpMessageHandler
    {
        public Guid Project { get; } = Guid.NewGuid();
        public bool Teacher { get; init; }
        public string Description { get; init; } = "Vi bygger en portal for elever.";
        public string Source { get; init; } = "readme";
        public string? Subject { get; private set; }
        public string? Query { get; private set; }
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;
        public static readonly byte[] WebP = Convert.FromBase64String("UklGRiIAAABXRUJQVlA4IBYAAAAwAQCdASoBAAEADsD+JaQAA3AAAAAA");
        public byte[]? Upload { get; private set; }
        private string _alt = "Gammelt billede";
        private Guid _cover = Guid.NewGuid();
        private readonly Guid _hold = Guid.NewGuid(), _quest = Guid.NewGuid();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            static HttpResponseMessage Result<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/me/actions") return new(HttpStatusCode.NoContent);
            if (path == $"/api/group-projects/{Project}")
                return Result(new ProjectCard(Project, _hold, _hold, "H2", "", "H2", "Atlas", "Projektgrupper",
                    "Atlas", Description, "", null, null, 4, Teacher, !Teacher, ["Ali", "Maja"], [], [], _cover, 0, 3,
                    "ready", "synced", false, [new(_quest, "Vis et billede", null, false, true, null, 0, [], 0,
                        "image", Completed: Upload != null)], false, false, false, CoverAlt: _alt));
            if (path == $"/api/projects/group/{Project}/cover-preview")
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Null(request.Content);
                Subject = request.Headers.GetValues(NotebookCoverRules.SubjectHeader).Single();
                Query = request.RequestUri.Query;
                var response = new HttpResponseMessage(Status) { Content = new ByteArrayContent(WebP) };
                response.Content.Headers.ContentType = new("image/webp");
                response.Headers.Add("X-LUP-Project-GitHub", Source);
                return response;
            }
            if (path == $"/api/projects/group/{Project}/media")
            {
                if (request.Method == HttpMethod.Post)
                {
                    var fields = Assert.IsType<MultipartFormDataContent>(request.Content)
                        .ToDictionary(part => part.Headers.ContentDisposition!.Name!.Trim('"'));
                    Assert.False(fields.ContainsKey("questId"));
                    Assert.Equal("image", await fields["kind"].ReadAsStringAsync(ct));
                    Assert.Equal("projektbillede.webp", fields["file"].Headers.ContentDisposition!.FileName!.Trim('"'));
                    _alt = await fields["title"].ReadAsStringAsync(ct);
                    Upload = await fields["file"].ReadAsByteArrayAsync(ct);
                    _cover = Guid.NewGuid();
                    return Result(new ProjectMediaStatus(Guid.NewGuid(), _alt, "ready", DateTimeOffset.UtcNow, false));
                }
                return Result(new ProjectMediaView(!Teacher, [],
                    [new(_cover, "image", _alt, 1, "Ali", DateTimeOffset.UtcNow, null, null, null, null, null, [], [])], []));
            }
            if (path == $"/api/files/{_cover}/preview")
                return Result(new FilePreview(_cover, "projekt.webp", "image/webp", 100, "image", "/projekt.webp",
                    "/download", null, DateTimeOffset.UtcNow.AddMinutes(5)));
            throw new InvalidOperationException(path);
        }
    }
}
