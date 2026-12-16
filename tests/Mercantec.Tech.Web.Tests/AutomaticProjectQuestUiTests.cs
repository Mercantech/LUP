using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;
using Mercantec.Tech.Web.Pages;
using Microsoft.AspNetCore.Components.Forms;

namespace Mercantec.Tech.Web.Tests;

public sealed class AutomaticProjectQuestUiTests
{
    [Fact]
    public async Task ProjectShowsPublishedGoalsOnceAndCountsDescriptionWordsBeforeTheServerApproves()
    {
        using var api = new Fixture();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<GroupProjectPage>(p => p.Add(c => c.Id, api.Project));
        Assert.Equal("1 af 4 løst", page.WaitForElement(".project-goals .score").TextContent.Trim());
        Assert.DoesNotContain("Skjult quest", page.Markup);
        Assert.Contains("Planlæg", page.Find("aside").TextContent);
        Assert.DoesNotContain("Skriv en README", page.Find("aside").TextContent);
        Assert.Contains("42 af 100 ord", page.Find(".goal[data-kind=readme]").TextContent);
        Assert.Contains("hente ændringer fra GitHub", page.Find(".goal[data-kind=readme]").TextContent);
        Assert.Equal("42", page.Find(".goal[data-kind=readme] progress").GetAttribute("value"));
        Assert.Equal($"/projects/group/{api.Project}/git", page.Find(".goal[data-kind=readme] .secondary").GetAttribute("href"));
        Assert.Equal($"/projects/group/{api.Project}/video", page.Find(".goal[data-kind=video] .secondary").GetAttribute("href"));
        Assert.Contains("Feedback (1)", page.Find(".goal[data-kind=image] .goal-action").TextContent);
        Assert.Contains("hele gruppen", page.WaitForElement(".presentation .reward").TextContent);
        Assert.Empty(page.FindAll(".presentation .upload select"));
        Assert.Contains("Quest løst", page.Find(".image-row .reward").TextContent);

        page.Find(".goal[data-kind=description] button").Click();
        page.Find(".edit textarea").Input("Tre klare ord `udeladt kode` https://example.com");
        Assert.Contains("3 af 30 ord", page.Find(".word-goal").TextContent);
        var text = string.Join(" ", Enumerable.Repeat("et projekt med god dokumentation", 6));
        page.Find(".edit textarea").Input(text);
        page.Find(".goal[data-kind=description] button").Click();
        Assert.Contains("30 af 30 ord", page.Find(".word-goal").TextContent);
        Assert.DoesNotContain("Quest løst", page.Find(".word-goal").TextContent);
        page.Find("form.edit").Submit();
        page.WaitForAssertion(() => Assert.Equal("2 af 4 løst", page.Find(".project-goals .score").TextContent.Trim()));
        Assert.Equal(text, page.Find(".description").TextContent);
        Assert.NotEmpty(page.FindAll(".goal.solved[data-kind=description]"));
    }

    [Theory]
    [InlineData("video", "demo.mp4", "video/mp4")]
    [InlineData("image", "demo.webp", "image/webp")]
    public async Task MediaUploadsLetTheServerSelectTheAutomaticQuest(string kind, string file, string mime)
    {
        using var api = new Fixture();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var quest = new ProjectQuestSummary(Guid.NewGuid(), "Vis projektet", null, false, true, null, 0, [], 0, kind);
        var page = context.Render<ProjectMediaUpload>(p => p.Add(c => c.ProjectId, api.Project)
            .Add(c => c.IsVideo, kind == "video").Add(c => c.AutomaticQuest, quest));
        Assert.Contains("hele gruppen", page.Find(".reward").TextContent);
        Assert.Empty(page.FindAll("select"));
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], file, null, mime));
        if (kind == "image")
        {
            Assert.True(page.Find("button.action").HasAttribute("disabled"));
            page.Find(".field input").Input("Spillets startskærm");
        }
        page.Find("button.action").Click();
        page.WaitForAssertion(() => Assert.Equal(kind, api.MediaKind));
        Assert.False(api.SentQuestId);
    }

    [Fact]
    public async Task ReadmeEditorTracksDraftWordsAndRefreshesTheQuestAfterSync()
    {
        using var api = new Fixture();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<GroupProjectPage>(p => p.Add(c => c.Id, api.Project).Add(c => c.Section, "git"));
        Assert.Contains("42 af 100 ord", page.WaitForElement(".word-goal").TextContent);
        Assert.Contains("README.md", page.WaitForElement(".git-files .entry").TextContent);
        Assert.Contains("GitHubs standardgren", page.Find(".readme-sync-help").TextContent);
        Assert.Contains("Hent seneste", page.Find(".readme-sync-help").TextContent);
        api.ChangeReadmeOnGitHub(string.Join(" ", Enumerable.Repeat("spil", 62)));
        page.FindAll("button").Single(b => b.TextContent.Trim() == "Hent seneste").Click();
        page.WaitForAssertion(() => Assert.Contains("62 af 100 ord", page.Find(".word-goal").TextContent));
        page.FindAll("button").Single(b => b.TextContent.Trim() == "Redigér README").Click();
        var prose = string.Join(" ", Enumerable.Repeat("et projekt med god dokumentation", 20));
        page.Find(".editor textarea").Input($"# {prose}\n\n```\ntrailer code\n```");
        Assert.Contains("Kladde · 100 af 100 ord", page.Find(".word-goal").TextContent);
        Assert.DoesNotContain("Quest løst", page.Find(".word-goal").TextContent);
        page.FindAll("button").Single(b => b.TextContent.Trim() == "Udgiv README på GitHub").Click();
        page.WaitForAssertion(() => Assert.Contains("Quest løst", page.Find(".word-goal").TextContent));
        Assert.Empty(page.FindAll(".editor textarea"));
    }

    [Fact]
    public async Task PausedProjectExplainsWhyAnUntouchedReadmeAndAVideoDoNotAwardCredit()
    {
        using var api = new Fixture { Paused = true, Template = true };
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<GroupProjectPage>(p => p.Add(c => c.Id, api.Project));
        Assert.Contains("efter pausen", page.WaitForElement(".goal-paused").TextContent);
        Assert.Contains("Skabelonen tæller ikke", page.Find(".goal[data-kind=readme]").TextContent);
        Assert.Empty(page.FindAll(".goal[data-kind=readme] progress"));
        Assert.Contains("på pause", page.WaitForElement(".presentation .reward").TextContent);
        Assert.Equal($"/projects/group/{api.Project}/video?image=true", ProjectQuestLinks.Open(api.Project, "image"));
    }

    [Fact]
    public async Task TeacherCanUpdateRequirementsAndVersionWhileCustomVideoStaysInControl()
    {
        using var api = new Fixture();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<ProjectQuestSettingsPanel>(p => p.Add(c => c.HoldId, api.Hold));
        Assert.True(page.WaitForElement(".use-video").HasAttribute("disabled"));
        Assert.False(page.Find(".use-video").HasAttribute("checked"));
        page.Find(".readme-words").Input("2001");
        Assert.True(page.Find(".save-quests").HasAttribute("disabled"));
        Assert.Equal("true", page.Find(".readme-words").GetAttribute("aria-invalid"));
        page.Find(".readme-words").Input("2000");
        page.Find(".use-description").Change(false);
        page.Find(".save-quests").Click();
        page.WaitForAssertion(() => Assert.Contains("gemt", page.Find(".quest-settings [role=status]").TextContent));
        Assert.Equal(new ProjectQuestSettings(new(ReadmeWords: 2000, Description: false), 7, true), api.Sent);
        Assert.True(page.Find(".save-quests").HasAttribute("disabled"));

        page.Find(".use-image").Change(false);
        page.Find(".save-quests").Click();
        page.WaitForAssertion(() => Assert.Equal(8, api.Sent!.Version));
        Assert.False(api.Sent!.Options.Image);
    }

    [Fact]
    public async Task RemovingOwnVideoRestoresDefaultAndKeepsUnsavedWordTargetWithNewVersion()
    {
        using var api = new Fixture();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<ProjectQuestSettingsPanel>(p => p.Add(c => c.HoldId, api.Hold));
        page.WaitForElement(".readme-words").Input("125");
        page.WaitForElement(".video-settings .rule input").Change(false);
        page.WaitForAssertion(() => Assert.True(page.Find(".use-video").HasAttribute("checked")));
        Assert.False(page.Find(".use-video").HasAttribute("disabled"));
        Assert.Equal("125", page.Find(".readme-words").GetAttribute("value"));
        page.Find(".save-quests").Click();
        page.WaitForAssertion(() => Assert.Equal(new ProjectQuestSettings(new(ReadmeWords: 125), 8, false), api.Sent));
    }

    [Fact]
    public async Task ConflictLeavesTheDraftVisibleUntilTheTeacherReloads()
    {
        using var api = new Fixture { Conflict = true };
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<ProjectQuestSettingsPanel>(p => p.Add(c => c.HoldId, api.Hold));
        page.WaitForElement(".readme-words").Input("220");
        page.Find(".save-quests").Click();
        var reload = page.WaitForElement(".quest-settings [role=alert] button");
        Assert.Equal("220", page.Find(".readme-words").GetAttribute("value"));
        reload.Click();
        page.WaitForAssertion(() => Assert.Equal("100", page.Find(".readme-words").GetAttribute("value")));
        Assert.Empty(page.FindAll(".quest-settings [role=alert]"));
    }

    [Fact]
    public async Task HoldFiltersOnlyCountVisibleUnsolvedQuests()
    {
        using var api = new Fixture();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<GroupProjectBoardPanel>(p => p.Add(c => c.HoldId, api.Hold));
        Assert.Contains("1 af 4 løst", page.WaitForElement(".quest-progress").TextContent);
        Assert.DoesNotContain("Skjult quest", page.Markup);
        page.Find(".tools select").Change("image");
        Assert.Empty(page.FindAll("article"));
        page.Find(".tools select").Change("readme");
        Assert.Contains("42 af 100 ord", Assert.Single(page.FindAll("article")).TextContent);
    }

    private sealed class Fixture : HttpMessageHandler
    {
        public Guid Project { get; } = Guid.NewGuid();
        public Guid Hold { get; } = Guid.NewGuid();
        public bool Paused { get; init; }
        public bool Conflict { get; init; }
        public bool Template { get; init; }
        public string? MediaKind { get; private set; }
        public bool SentQuestId { get; private set; }
        public ProjectQuestSettings? Sent { get; private set; }
        private ProjectQuestSettings _settings = new(new(), 7, true);
        private readonly Guid _customVideo = Guid.NewGuid();
        private string _description = "";
        private string? _readme;
        private string _sha = "abc";
        public void ChangeReadmeOnGitHub(string text) { _readme = text; _sha = "def"; }
        private readonly Guid _descriptionQuest = Guid.NewGuid();

        private ProjectCard Card() =>
            new(Project, Hold, Guid.NewGuid(), "H2", "", "H2", "Atlas", "Projektgrupper",
                "Atlas", _description, "", null, null, 2, false, true, ["Ali", "Maja"], [], [], null, 0, 3,
                "ready", "synced", false, [
                    new(Guid.NewGuid(), "Planlæg", null, false, true, null, 0, [], 0),
                    new(Guid.NewGuid(), "Skjult quest", null, false, false, null, 0, [], 0, "image"),
                    new(_descriptionQuest, "Fortæl om projektet", null, false, true, null, 0, [], 0,
                        "description", 30, ProjectQuestWords.Count(_description), ProjectQuestWords.HasEnough(_description, 30)),
                    new(Guid.NewGuid(), "Skriv en README", null, false, true, null, 0, [], 0,
                        "readme", 100, _readme == null ? 42 : ProjectQuestWords.Count(_readme),
                        ProjectQuestWords.HasEnough(_readme, 100), TemplateReadme: Template),
                    new(Guid.NewGuid(), "Vis et billede", null, false, true, Guid.NewGuid(), 1, [Guid.NewGuid()], 1,
                        "image", Completed: true),
                    new(Guid.NewGuid(), "Vis en film", null, false, true, null, 0, [], 0, "video")
                ], false, false, false, AutomationPaused: Paused);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            static HttpResponseMessage Result<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
            var path = request.RequestUri!.AbsolutePath;
            if (path == $"/api/group-projects/{Project}/logbook") return new(HttpStatusCode.NotFound);
            if (path == $"/api/group-projects/{Project}")
            {
                if (request.Method == HttpMethod.Put)
                    _description = (await request.Content!.ReadFromJsonAsync<EditGroupProject>(ct))!.Description;
                return Result(Card());
            }
            if (path == $"/api/github-classroom/projects/{Project}")
                return Result(new ProjectGitState("ready", null, "Mercantec-GHC/spil-atlas", "https://github.com/Mercantec-GHC/spil-atlas",
                    "main", null, true, [], 1, [], true, true, IsPublic: true));
            if (path == $"/api/github-classroom/projects/{Project}/files")
                return Result(new ProjectGitDirectory("main", "", [new("README.md", "file", 180)]));
            if (path == $"/api/github-classroom/projects/{Project}/readme")
            {
                if (request.Method == HttpMethod.Put)
                {
                    _readme = (await request.Content!.ReadFromJsonAsync<SaveProjectReadme>(ct))!.Text;
                    _sha = "987";
                }
                return Result(new ProjectReadme("synced", "main", _sha,
                    _readme ?? string.Join(" ", Enumerable.Repeat("spil", 42)), null, null, null, null, null));
            }
            if (path == "/api/group-projects") return Result(new GroupProjectBoard([Card()], true, [], Paused, 1, 0));
            if (path == $"/api/projects/group/{Project}/media")
            {
                if (request.Method != HttpMethod.Post) return Result(new ProjectMediaView(true, [], [], [], Paused));
                var form = Assert.IsType<MultipartFormDataContent>(request.Content);
                var fields = form.ToDictionary(part => part.Headers.ContentDisposition!.Name!.Trim('"'));
                SentQuestId = fields.ContainsKey("questId");
                MediaKind = await fields["kind"].ReadAsStringAsync(ct);
                return Result(new ProjectMediaStatus(Guid.NewGuid(), "Demo", "received", DateTimeOffset.UtcNow, false));
            }
            if (path == $"/api/holds/{Hold}/project-video/{_customVideo}" && request.Method == HttpMethod.Put)
            {
                var rule = await request.Content!.ReadFromJsonAsync<SetProjectVideo>(ct);
                _settings = _settings with { CustomVideo = rule!.Enabled, Version = _settings.Version + 1 };
                return Result(true);
            }
            if (path == $"/api/holds/{Hold}/project-video")
                return Result(new ProjectVideoSetting[] { new(new(_customVideo, "Trailer", null, 50, 25, null, null, null,
                    "hold", true, _settings.CustomVideo), ["Atlas"], Paused) });
            if (path == $"/api/projects/hold/{Hold}/automatic-quests")
            {
                if (request.Method == HttpMethod.Put)
                {
                    Sent = await request.Content!.ReadFromJsonAsync<ProjectQuestSettings>(ct);
                    if (Conflict) return new(HttpStatusCode.Conflict) { Content = JsonContent.Create(new { error = "conflict" }) };
                    _settings = Sent! with { Version = _settings.Version + 1 };
                }
                return Result(_settings);
            }
            throw new InvalidOperationException(path);
        }
    }
}
