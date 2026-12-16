using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Integrations.OpenAI;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Api.Notebooks;
using Mercantec.Tech.Api.Storage;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class ProjectMediaTests
{
    private sealed class CoverAi : INotebookCoverGenerator
    {
        public bool IsConfigured { get; set; } = true;
        public HttpStatusCode? Failure { get; set; }
        public string? Input { get; private set; }
        public NotebookCoverArtDirection? Artwork { get; private set; }
        public Func<Task>? AfterGeneration { get; set; }

        public async Task<byte[]> GenerateAsync(string title, IReadOnlyList<string> excerpts, CancellationToken ct,
            NotebookCoverArtDirection? artwork = null, NotebookCoverCourseLabel? course = null, string? illustrationDescription = null)
        {
            Input = title + "\n" + string.Join("\n", excerpts);
            Artwork = artwork;
            if (Failure.HasValue) throw new HttpRequestException("private provider details", null, Failure);
            if (AfterGeneration != null) await AfterGeneration();
            using var bitmap = new SKBitmap(16, 9);
            bitmap.Erase(SKColors.Green);
            using var image = SKImage.FromBitmap(bitmap);
            using var webp = image.Encode(SKEncodedImageFormat.Webp, 90);
            return webp.ToArray();
        }
    }

    private sealed class CoverGitHub(string scenario) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Assert.Null(request.Headers.Authorization);
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("fixture.invalid", request.RequestUri!.Host);
            if (scenario == "unavailable") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
            object data;
            if (request.RequestUri.PathAndQuery == "/repositories/75") data = new
            {
                id = 75, name = "robot-spil", full_name = "Mercantec-GHC/robot-spil",
                owner = new { id = scenario == "moved" ? 11 : ProjectGitDefaults.OrganizationId, login = "Mercantec-GHC" },
                @private = scenario == "privatized", visibility = scenario == "privatized" ? "private" : "public"
            };
            else
            {
                Assert.Equal("/repos/Mercantec-GHC/robot-spil/contents/README.md", request.RequestUri.PathAndQuery);
                const string text = "Magnetarme der samler farvede klodser\n<!-- hemmeligt -->\n```\nkodeeksempel\n```\n" +
                    "![illustration](https://privat.example)\nAdgangskode: udelad\nforfatter: Person";
                data = new
                {
                    type = "file", path = "README.md", encoding = "base64", size = Encoding.UTF8.GetByteCount(text),
                    sha = new string(scenario == "changed" ? 'b' : 'a', 40), content = Convert.ToBase64String(Encoding.UTF8.GetBytes(text))
                };
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(data) });
        }
    }

    private ProjectCoverController CoverPreview(Guid user, CoverAi ai, CoverGitHub handler, IObjectStorage? mediaStore = null)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://fixture.invalid/") };
        var github = new GitHubClassroomClient(http, new EphemeralDataProtectionProvider());
        var controller = As(new ProjectCoverController(db, mediaStore ?? storage, github, ai, new NotebookCoverArtwork(db, mediaStore ?? storage)), user);
        controller.Request.Headers[NotebookCoverRules.SubjectHeader] = user.ToString();
        return controller;
    }

    private async Task<int> PrepareCoverAsync(string scenario)
    {
        var p = await db.GroupProjects.SingleAsync();
        p.Title = "Intern titel";
        p.Description = "Et spil i Godot om robotter og sortering.\nMaja@example.org\n`internKode`";
        p.GitPaused = scenario == "paused";
        var binding = Guid.NewGuid();
        db.ClassroomBindings.Add(new()
        {
            Id = binding, HoldId = hold, TeacherSub = teacher, TeacherGitHubId = 12,
            OrganizationId = ProjectGitDefaults.OrganizationId, Login = ProjectGitDefaults.Organization, ProtectedToken = "privatecredential"
        });
        db.ProjectRepositories.Add(new()
        {
            ProjectId = project, BindingId = binding, Status = "ready", RepositoryId = 75,
            FullName = "Mercantec-GHC/robot-spil", Url = "https://github.com/Mercantec-GHC/robot-spil",
            IsPublic = scenario != "private", ReadmeStatus = scenario == "conflict" ? "conflict" : "synced",
            ReadmeSha = new string('a', 40), ReadmeText = "Privat lokal kopi", ReadmeAuthor = "Maja",
            ReadmeBaselineSha = scenario == "template" ? new string('a', 40) : null
        });
        await db.SaveChangesAsync();
        return p.Version;
    }

    [Fact]
    public async Task A_preview_uses_course_artwork_and_verified_public_prose_but_only_accepting_it_creates_awards()
    {
        var version = await PrepareCoverAsync("public");
        var ai = new CoverAi();
        var controller = CoverPreview(maja, ai, new CoverGitHub("public"));
        var result = Assert.IsType<FileContentResult>(await controller.Preview(project, version, default));
        Assert.Equal("image/webp", result.ContentType);
        Assert.Equal("readme", controller.Response.Headers["X-LUP-Project-GitHub"].ToString());
        Assert.Contains("Godot", ai.Input);
        Assert.Contains("robot spil", ai.Input);
        Assert.Contains("Magnetarme", ai.Input);
        Assert.NotEmpty(ai.Artwork!.References);
        foreach (var excluded in new[] { "Maja", "Intern titel", "internKode", "hemmeligt", "kodeeksempel", "udelad", "Person", "privat", "example" })
            Assert.DoesNotContain(excluded, ai.Input!, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(await db.ProjectMediaReceipts.ToArrayAsync());
        Assert.Empty(await db.FileAssets.ToArrayAsync());
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());
        var upload = Value<ProjectMediaStatus>(await Media(maja).Upload(project, Guid.NewGuid(), "image",
            "Robotter", null, File("projekt.webp", result.FileContents), default));
        Assert.Equal("ready", upload.State);
        var imageQuest = await db.LearningQuests.SingleAsync(q => q.ProjectRequirement == "image");
        Assert.Equal(2, await db.QuestGoldAwards.CountAsync(a => a.QuestId == imageQuest.Id));
    }

    [Theory]
    [InlineData("paused", 0, "none")]
    [InlineData("private", 0, "none")]
    [InlineData("moved", 1, "none")]
    [InlineData("privatized", 1, "none")]
    [InlineData("unavailable", 1, "none")]
    [InlineData("conflict", 1, "repository")]
    [InlineData("template", 1, "repository")]
    [InlineData("changed", 2, "repository")]
    public async Task A_preview_ignores_unverified_content_and_can_use_the_description_alone(string scenario, int calls, string source)
    {
        var version = await PrepareCoverAsync(scenario);
        var ai = new CoverAi();
        var github = new CoverGitHub(scenario);
        var controller = CoverPreview(maja, ai, github);
        Assert.IsType<FileContentResult>(await controller.Preview(project, version, default));
        Assert.Equal(calls, github.Calls);
        Assert.Equal(source, controller.Response.Headers["X-LUP-Project-GitHub"].ToString());
        Assert.Contains("Godot", ai.Input);
        Assert.DoesNotContain("Magnetarme", ai.Input);
        Assert.DoesNotContain("lokal kopi", ai.Input);
        Assert.Equal(source == "repository", ai.Input!.Contains("robot spil"));
    }

    [Fact]
    public async Task Preview_requires_cover_access_saved_description_and_matching_account_and_version()
    {
        var ai = new CoverAi();
        var github = new CoverGitHub("public");
        var controller = CoverPreview(maja, ai, github);
        var version = await db.GroupProjects.Select(p => p.Version).SingleAsync();
        Assert.IsType<BadRequestObjectResult>(await controller.Preview(project, version, default));
        version = await PrepareCoverAsync("public");
        Assert.IsType<NotFoundResult>(await CoverPreview(bo, ai, github).Preview(project, version, default));
        Assert.IsType<NotFoundResult>(await CoverPreview(otherTeacher, ai, github).Preview(project, version, default));
        Assert.IsType<ConflictObjectResult>(await controller.Preview(project, version + 1, default));
        controller.Request.Headers[NotebookCoverRules.SubjectHeader] = ali.ToString();
        Assert.IsType<ConflictObjectResult>(await controller.Preview(project, version, default));
        Assert.Null(ai.Input);
        Assert.Equal(0, github.Calls);
        ai.AfterGeneration = () => db.LearningGroupMembers.Where(m => m.MembershipId == first).ExecuteDeleteAsync();
        Assert.IsType<ConflictObjectResult>(await CoverPreview(maja, ai, github).Preview(project, version, default));
        Assert.Empty(await db.ProjectMedia.ToArrayAsync());
    }

    [Fact]
    public async Task Managing_teacher_can_preview_and_publish_a_cover_without_submitting_work_for_the_group()
    {
        var version = await PrepareCoverAsync("public");
        var ai = new CoverAi();
        var preview = CoverPreview(teacher, ai, new CoverGitHub("public"));
        var result = Assert.IsType<FileContentResult>(await preview.Preview(project, version, default));
        Assert.Contains("Magnetarme", ai.Input);
        Assert.Empty(await db.ProjectMediaReceipts.ToArrayAsync());

        var id = Guid.NewGuid();
        var media = Media(teacher);
        var permissions = Value<ProjectMediaView>(await media.List(project, default));
        Assert.True(permissions.CanUploadImage);
        Assert.False(permissions.CanUpload);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var status = Value<ProjectMediaStatus>(await media.Upload(project, id, "image", "Robotter", null,
                File("projekt.webp", result.FileContents), default));
            Assert.Equal("ready", status.State);
        }
        var student = Value<ProjectMediaView>(await Media(maja).List(project, default));
        Assert.True(student.CanUploadImage);
        Assert.True(student.CanUpload);
        var cover = Assert.Single(student.Versions);
        Assert.Equal("Underviser", cover.Uploader);
        Assert.Null(cover.RevisionId);
        Assert.Null(cover.Quest);
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());
        Assert.Empty(await db.SubmissionRevisions.ToArrayAsync());
        Assert.True(await new FileAuthorization(db).CanReadAsync(await db.FileAssets.SingleAsync(), User(ali), default));

        Value<ProjectMediaStatus>(await Media(maja).Upload(project, Guid.NewGuid(), "image",
            "Gruppens robot", null, File("robot.webp", result.FileContents), default));
        Assert.Equal(2, await db.ProjectMedia.CountAsync());
        Assert.Equal(2, await db.QuestGoldAwards.CountAsync());
    }

    [Fact]
    public async Task Teacher_losing_access_during_generation_cannot_receive_or_publish_the_image()
    {
        var version = await PrepareCoverAsync("public");
        var ai = new CoverAi { AfterGeneration = () => db.Hold.ExecuteUpdateAsync(s => s.SetProperty(h => h.Archived, true)) };
        var controller = CoverPreview(teacher, ai, new CoverGitHub("public"));
        Assert.IsType<ConflictObjectResult>(await controller.Preview(project, version, default));
        Assert.IsType<NotFoundResult>(await Media(teacher).Upload(project, Guid.NewGuid(), "image",
            "Robot", null, File("robot.png", [1]), default));
        Assert.Empty(await db.ProjectMediaReceipts.ToArrayAsync());
    }

    [Fact]
    public async Task Disabled_storage_prevents_both_repository_reads_and_paid_generation()
    {
        var version = await PrepareCoverAsync("public");
        var ai = new CoverAi();
        var github = new CoverGitHub("public");
        var controller = CoverPreview(maja, ai, github, new DisabledObjectStorage());
        var result = Assert.IsType<ObjectResult>(await controller.Preview(project, version, default));
        Assert.Equal(503, result.StatusCode);
        Assert.Contains("object_storage_disabled", result.Value!.ToString());
        Assert.Null(ai.Input);
        Assert.Equal(0, github.Calls);
    }

    [Theory]
    [InlineData(null, 503)]
    [InlineData(HttpStatusCode.TooManyRequests, 429)]
    [InlineData(HttpStatusCode.BadGateway, 502)]
    public async Task Cover_quota_and_provider_failures_are_safe_to_retry(HttpStatusCode? failure, int expected)
    {
        var policy = typeof(ProjectCoverController).GetMethod(nameof(ProjectCoverController.Preview))!
            .GetCustomAttribute<EnableRateLimitingAttribute>();
        Assert.Equal(NotebookCoverGenerator.RateLimitPolicy, policy!.PolicyName);
        var version = await PrepareCoverAsync("private");
        var ai = new CoverAi { IsConfigured = failure.HasValue, Failure = failure };
        var result = await CoverPreview(maja, ai, new CoverGitHub("private")).Preview(project, version, default);
        var issue = Assert.IsType<ObjectResult>(result);
        Assert.Equal(expected, issue.StatusCode);
        Assert.DoesNotContain("private provider details", issue.Value!.ToString());
        Assert.Empty(await db.ProjectMediaReceipts.ToArrayAsync());
    }

    [Fact]
    public void Cover_prose_is_bounded_and_omits_code_contact_details_and_credentials()
    {
        var excerpt = ProjectCoverSource.Excerpt("Dansk C#\n> https://example.invalid\ntelefon 12345678\n" +
            "ghp_abc123\n<!-- intern -->\n\tindrykket\n" + string.Join(" ", Enumerable.Repeat("projekt", 8000)));
        Assert.StartsWith("Dansk C#", excerpt);
        Assert.InRange(excerpt.Length, 900, 1000);
        foreach (var text in new[] { "example", "12345678", "abc123", "intern", "indrykket" }) Assert.DoesNotContain(text, excerpt);
    }
}
