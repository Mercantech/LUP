using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GitHubClassroomWorkflowTests
{
    [Fact]
    public async Task Creating_a_group_with_the_second_of_two_templates_reserves_it_and_the_worker_generates_it_once()
    {
        const string firstTemplate = "Mercantec-GHC/first", selected = "Mercantec-GHC/starter";
        var generated = new List<string>();
        using var remote = new HttpClient(new Handler(async (request, ct) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get && path == $"/repos/{firstTemplate}")
                return Json(new
                {
                    id = 101, is_template = true, full_name = firstTemplate, owner = new { id = ProjectGitDefaults.OrganizationId },
                    @private = false, visibility = "public"
                });
            if (request.Method == HttpMethod.Get && path == $"/repos/{firstTemplate}/contents")
                return Json(new[] { new { name = "first.html", type = "file" } });
            if (request.Method == HttpMethod.Post && path.EndsWith("/generate")) generated.Add(path);
            return await ServeGitHub(request, ct);
        })) { BaseAddress = new Uri("https://fixture.invalid/") };
        var github = new GitHubClassroomClient(remote, protection);
        var profiles = new GitHubProfileSources(new FakeClients((_, _) => throw new InvalidOperationException("Unexpected profile lookup")));
        var settings = new GitHubClassroomController(db, new CourseAccess(db), profiles, github)
            { ControllerContext = As(teacher).ControllerContext };
        await settings.SetProjectPolicy(hold, new(binding, true, [firstTemplate, selected]), default);
        var offer = Read<GroupRepositoryOffer>(await settings.GroupRepositories(hold, default));
        Assert.True(offer.AllowEmpty);
        Assert.Equal(new[] { firstTemplate, selected }, offer.Templates.Select(t => t.FullName));
        Assert.False((await db.ProjectGitPolicies.SingleAsync()).AutoProvision);

        var groups = new GroupsController(db, new CourseAccess(db), github) { ControllerContext = As(teacher).ControllerContext };
        var memberId = await db.Memberships.Where(m => m.UserSub == alice).Select(m => m.Id).SingleAsync();
        var input = new SaveLearningGroup(hold, "Skovholdet", [memberId], RequestId: Guid.NewGuid(),
            Repository: new(selected, offer.Version));
        var group = Read<LearningGroupView>(await groups.Create(input, default));
        db.ChangeTracker.Clear();
        var pending = await db.ProjectRepositories.SingleAsync();
        Assert.Equal(group.Id, pending.ProjectId);
        Assert.Equal(selected, pending.Template);
        Assert.Equal(binding, pending.BindingId);
        Assert.Equal("pending", pending.Status);
        Assert.Null(pending.RepositoryId);
        Assert.Equal(0, createCalls);

        await using var container = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseSqlite(connection))
            .AddSingleton(github)
            .AddScoped<ProjectGitService>()
            .BuildServiceProvider();
        using var worker = new ProjectGitWorker(container.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ProjectGitWorker>.Instance);
        await worker.RunOnceAsync(default);
        await worker.RunOnceAsync(default);
        db.ChangeTracker.Clear();
        var ready = await db.ProjectRepositories.SingleAsync();
        Assert.Equal("ready", ready.Status);
        Assert.Equal(selected, ready.Template);
        Assert.True(ready.IsPublic);
        Assert.Equal($"/repos/{selected}/generate", Assert.Single(generated));
        Assert.Equal(1, generatedCopies);
        Assert.Equal(1, createCalls);
        Assert.False(Assert.Single(repoPrivacy).Value);
    }
}
