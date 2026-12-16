using System.Net;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GitHubClassroomWorkflowTests
{
    private const string PreviewStarter = "Mercantec-GHC/starter";

    private GitHubClassroomController PreviewController(Guid user, Func<HttpRequestMessage, Task<HttpResponseMessage>>? send = null,
        IMemoryCache? cache = null)
    {
        var client = new HttpClient(new Handler((request, _) =>
        {
            Assert.Null(request.Headers.Authorization);
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("fixture.invalid", request.RequestUri!.Host);
            return send?.Invoke(request) ?? throw new InvalidOperationException("Unexpected network request");
        })) { BaseAddress = new Uri("https://fixture.invalid/") };
        var profiles = new GitHubProfileSources(new FakeClients((_, _) => throw new InvalidOperationException("Unexpected profile lookup")));
        return new(db, new CourseAccess(db), profiles, new GitHubClassroomClient(client, protection), cache)
        {
            ControllerContext = As(user).ControllerContext
        };
    }

    private async Task<int> OfferStarterAsync() => Read<SaveProjectGitPolicy>(await As(teacher)
        .SetProjectPolicy(hold, new(binding, true, [PreviewStarter]), default)).Version;

    private static HttpResponseMessage PreviewMetadata(bool isPublic = true, bool isTemplate = true) => Json(new
    {
        id = 100, is_template = isTemplate, full_name = PreviewStarter, owner = new { id = ProjectGitDefaults.OrganizationId },
        @private = !isPublic, visibility = isPublic ? "public" : "private", default_branch = "release/v1"
    });

    [Fact]
    public async Task Only_a_hold_manager_can_see_the_offer_and_standard_or_invalid_choices_never_query_GitHub()
    {
        var manager = PreviewController(teacher);
        var basic = Read<GroupRepositoryOffer>(await manager.GroupRepositories(hold, default));
        Assert.Equal(0, basic.Version);
        Assert.True(basic.AllowEmpty);
        Assert.Empty(basic.Templates);
        Assert.IsType<NoContentResult>(await manager.GroupRepositoryPreview(hold, basic.Version, null, default));

        var version = await OfferStarterAsync();
        var offer = Read<GroupRepositoryOffer>(await manager.GroupRepositories(hold, default));
        Assert.Equal(version, offer.Version);
        Assert.Equal(PreviewStarter, Assert.Single(offer.Templates).FullName);
        var json = JsonSerializer.Serialize(offer);
        Assert.DoesNotContain("demoToken", json);
        Assert.DoesNotContain(binding.ToString(), json);
        Assert.DoesNotContain(teacher.ToString(), json);
        Assert.DoesNotContain((await db.ClassroomBindings.SingleAsync()).ProtectedToken, json);
        var pupil = PreviewController(alice);
        Assert.IsType<NotFoundResult>(await pupil.GroupRepositories(hold, default));
        Assert.IsType<NotFoundResult>(await pupil.GroupRepositoryPreview(hold, version, PreviewStarter, default));
        Assert.IsType<NoContentResult>(await manager.GroupRepositoryPreview(hold, version, "", default));
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            manager.GroupRepositoryPreview(hold, version - 1, PreviewStarter, default))).StatusCode);
        Assert.Equal(400, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            manager.GroupRepositoryPreview(hold, version, "Mercantec-GHC/otherwise-public", default))).StatusCode);
        await db.Hold.ExecuteUpdateAsync(s => s.SetProperty(h => h.Archived, true));
        Assert.IsType<NotFoundResult>(await manager.GroupRepositories(hold, default));
    }

    [Fact]
    public async Task Repeated_previews_recheck_permissions_and_only_cache_one_policy_version()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var version = await OfferStarterAsync();
        int reads = 0;
        var controller = PreviewController(teacher, request =>
        {
            reads++;
            return Task.FromResult(request.RequestUri!.AbsolutePath.EndsWith("/starter")
                ? PreviewMetadata() : Json(new { tree = new[] { new { path = "README.md", type = "blob" } }, truncated = false }));
        }, cache);
        for (var i = 0; i < 2; i++)
            Read<GroupRepositoryTree>(await controller.GroupRepositoryPreview(hold, version, PreviewStarter, default));
        Assert.Equal(2, reads);
        Assert.IsType<NotFoundResult>(await PreviewController(alice, cache: cache)
            .GroupRepositoryPreview(hold, version, PreviewStarter, default));
        await controller.PauseProjectGit(hold, true, version, default);
        Read<GroupRepositoryTree>(await controller.GroupRepositoryPreview(hold, version + 1, PreviewStarter, default));
        Assert.Equal(4, reads);
    }

    [Fact]
    public async Task Paused_provisioning_still_allows_the_current_public_template_to_be_previewed()
    {
        var oldVersion = await OfferStarterAsync();
        var controller = PreviewController(teacher, request => Task.FromResult(request.RequestUri!.AbsolutePath.EndsWith("/starter")
            ? PreviewMetadata() : Json(new { tree = new[] { new { path = "README.md", type = "blob" } }, truncated = false })));
        await controller.PauseProjectGit(hold, true, oldVersion, default);
        var offer = Read<GroupRepositoryOffer>(await controller.GroupRepositories(hold, default));
        Assert.True(offer.Paused);
        Assert.NotEqual(oldVersion, offer.Version);
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            controller.GroupRepositoryPreview(hold, oldVersion, PreviewStarter, default))).StatusCode);
        var tree = Read<GroupRepositoryTree>(await controller.GroupRepositoryPreview(hold, offer.Version, PreviewStarter, default));
        Assert.Equal("README.md", Assert.Single(tree.Paths));
        Assert.True((await db.ProjectGitPolicies.AsNoTracking().SingleAsync()).Paused);
        Assert.Empty(await db.ProjectRepositories.ToArrayAsync());
    }

    [Fact]
    public async Task Preview_reads_the_actual_public_default_branch_and_nested_paths_without_opening_files_or_links()
    {
        var version = await OfferStarterAsync();
        var calls = 0;
        var controller = PreviewController(teacher, request =>
        {
            calls++;
            var uri = request.RequestUri!;
            if (uri.AbsolutePath == "/repos/Mercantec-GHC/starter") return Task.FromResult(PreviewMetadata());
            Assert.Equal("/repos/Mercantec-GHC/starter/git/trees/release/v1", Uri.UnescapeDataString(uri.AbsolutePath));
            Assert.Equal("?recursive=1", uri.Query);
            return Task.FromResult(Json(new
            {
                truncated = false, tree = new object[]
                {
                    new { path = "README.md", type = "blob", url = "https://not-followed.invalid/" },
                    new { path = "src", type = "tree" },
                    new { path = "src/Main.cs", type = "blob" },
                    new { path = "src/klasser/Æble.cs", type = "blob" },
                    new { path = ".github/workflows/test.yml", type = "blob" }
                }
            }));
        });
        var result = Read<GroupRepositoryTree>(await controller.GroupRepositoryPreview(hold, version, PreviewStarter, default));
        Assert.Equal(2, calls);
        Assert.Equal(PreviewStarter, result.FullName);
        Assert.False(result.Truncated);
        Assert.Equal(new[] { ".github/", ".github/workflows/", ".github/workflows/test.yml", "README.md",
            "src/", "src/Main.cs", "src/klasser/", "src/klasser/Æble.cs" }, result.Paths);
        Assert.Empty(await db.ProjectRepositories.ToArrayAsync());
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("github")]
    [InlineData("large")]
    public async Task Unsafe_or_incomplete_trees_are_explicitly_truncated(string scenario)
    {
        var version = await OfferStarterAsync();
        string[] paths = scenario switch
        {
            "invalid" => ["../unsafe", "/root", "src/..", "src//oops", "C:\\folder", "js/\u202etest", "src/\n", "ok.cs"],
            "large" => Enumerable.Range(0, 400).Select(i => $"class-{i}.cs").ToArray(),
            _ => ["one.cs"]
        };
        var controller = PreviewController(teacher, request => Task.FromResult(request.RequestUri!.AbsolutePath.EndsWith("/starter")
            ? PreviewMetadata() : Json(new { tree = paths.Select(path => new { path, type = "blob" }), truncated = scenario == "github" })));
        var result = Read<GroupRepositoryTree>(await controller.GroupRepositoryPreview(hold, version, PreviewStarter, default));
        Assert.True(result.Truncated);
        if (scenario == "large") Assert.Equal(300, result.Paths.Length);
        else Assert.Equal(scenario == "invalid" ? "ok.cs" : "one.cs", Assert.Single(result.Paths));
    }

    [Theory]
    [InlineData("private", 409)]
    [InlineData("ordinary", 409)]
    [InlineData("missing", 409)]
    [InlineData("rate", 429)]
    [InlineData("malformed", 502)]
    [InlineData("oversized", 502)]
    public async Task Rejected_templates_never_fetch_the_tree_or_expose_GitHub_response_content(string scenario, int status)
    {
        var version = await OfferStarterAsync();
        var calls = 0;
        var controller = PreviewController(teacher, request =>
        {
            calls++;
            Assert.Equal("/repos/Mercantec-GHC/starter", request.RequestUri!.AbsolutePath);
            return Task.FromResult(scenario switch
            {
                "private" => PreviewMetadata(isPublic: false),
                "ordinary" => PreviewMetadata(isTemplate: false),
                "missing" => Status(404),
                "rate" => Status(429),
                "oversized" => Json(new { description = new string('x', 300000) }),
                _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("upstream private detail") }
            });
        });
        var failure = await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            controller.GroupRepositoryPreview(hold, version, PreviewStarter, default));
        Assert.Equal(status, failure.StatusCode);
        Assert.DoesNotContain("upstream private detail", failure.Message);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task A_policy_change_during_a_preview_discards_the_response()
    {
        var version = await OfferStarterAsync();
        var controller = PreviewController(teacher, async request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/starter")) return PreviewMetadata();
            await db.ProjectGitPolicies.ExecuteUpdateAsync(s => s.SetProperty(p => p.Version, p => p.Version + 1));
            return Json(new { tree = new[] { new { path = "README.md", type = "blob" } }, truncated = false });
        });
        var failure = await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            controller.GroupRepositoryPreview(hold, version, PreviewStarter, default));
        Assert.Equal(409, failure.StatusCode);
    }
}
