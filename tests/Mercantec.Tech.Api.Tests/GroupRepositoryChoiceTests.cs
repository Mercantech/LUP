using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GitHubClassroomWorkflowTests
{
    private const string GroupStarter = "Mercantec-GHC/starter";
    private NotionGroupsController GroupManager() => new(db, new(db)) { ControllerContext = As(teacher).ControllerContext };

    [Fact]
    public async Task Missing_foreign_disabled_and_stale_group_choices_do_not_create_partial_projects()
    {
        await As(teacher).SetProjectPolicy(hold, new(binding, false, [GroupStarter]), default);
        var version = (await db.ProjectGitPolicies.SingleAsync()).Version;
        var memberId = await db.Memberships.Where(m => m.UserSub == alice).Select(m => m.Id).SingleAsync();
        var input = new SaveNotionGroup("Solo", [memberId], RequestId: Guid.NewGuid());
        var groups = GroupManager();
        var direct = new GroupsController(db, new(db)) { ControllerContext = As(teacher).ControllerContext };
        Assert.IsType<BadRequestObjectResult>(await direct.Create(new(hold, "Solo", [memberId]), default));
        Assert.IsType<BadRequestObjectResult>(await groups.Create(hold, input, default));
        Assert.IsType<BadRequestObjectResult>(await groups.Create(hold, input with { Repository = new(null, version) }, default));
        Assert.IsType<BadRequestObjectResult>(await groups.Create(hold, input with { Repository = new("other/starter", version) }, default));
        Assert.IsType<ConflictObjectResult>(await groups.Create(hold, input with { Repository = new(GroupStarter, version - 1) }, default));
        Assert.False(await db.LearningGroups.AnyAsync());
        Assert.False(await db.GroupProjects.AnyAsync());
        Assert.False(await db.ProjectRepositories.AnyAsync());
        Assert.Equal(0, createCalls);
    }

    [Fact]
    public async Task Paused_round_reserves_one_template_for_every_project_and_replays_even_after_a_policy_change()
    {
        await As(teacher).SetProjectPolicy(hold, new(binding, true, [GroupStarter]), default);
        await db.ProjectGitPolicies.ExecuteUpdateAsync(s => s.SetProperty(p => p.Paused, true));
        var version = (await db.ProjectGitPolicies.AsNoTracking().SingleAsync()).Version;
        var ids = await db.Memberships.Select(m => m.Id).ToArrayAsync();
        var input = new SaveNotionGroupBatch([new("Et", [ids[0]]), new("To", [ids[1]])], RequestId: Guid.NewGuid());
        var groups = GroupManager();
        Assert.IsType<BadRequestObjectResult>(await groups.CreateBatch(hold, input, default));
        input = input with { Repository = new(GroupStarter, version) };
        var mixed = input with { Groups = [input.Groups[0] with { Repository = new(null, version) }, input.Groups[1]] };
        Assert.IsType<BadRequestObjectResult>(await groups.CreateBatch(hold, mixed, default));
        var saved = Read<NotionGroupView[]>(await groups.CreateBatch(hold, input, default));
        await RunWorkerTwiceAsync();
        Assert.Equal(0, createCalls);
        db.ChangeTracker.Clear();
        var repos = await db.ProjectRepositories.ToArrayAsync();
        Assert.Equal(saved.Select(g => g.Id).Order(), repos.Select(r => r.ProjectId).Order());
        Assert.Equal(2, repos.Select(r => r.ProvisionName).Distinct().Count());
        Assert.All(repos, r => Assert.Equal(GroupStarter, r.Template));
        await db.ProjectGitPolicies.ExecuteUpdateAsync(s => s.SetProperty(p => p.Version, version + 1));
        var replay = Read<NotionGroupView[]>(await groups.CreateBatch(hold, input, default));
        Assert.Equal(saved.Select(g => g.Id), replay.Select(g => g.Id));
        Assert.IsType<ConflictObjectResult>(await groups.CreateBatch(hold, input with { Repository = new(null, version) }, default));
        Assert.Equal(2, await db.GroupProjects.CountAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Selecting_standard_before_setup_never_auto_substitutes_a_later_template(bool allowStandard)
    {
        var memberId = await db.Memberships.Where(m => m.UserSub == alice).Select(m => m.Id).SingleAsync();
        var group = Read<NotionGroupView>(await GroupManager().Create(hold,
            new("Solo", [memberId], Repository: new(null, 0)), default));
        Assert.True((await db.GroupProjects.SingleAsync(g => g.Id == group.Id)).DeferredStandardRepository);
        await As(teacher).SetProjectPolicy(hold, new(binding, allowStandard, [GroupStarter]), default);
        await RunWorkerTwiceAsync();
        db.ChangeTracker.Clear();
        Assert.Equal(0, generatedCopies);
        if (allowStandard)
        {
            var created = await db.ProjectRepositories.SingleAsync();
            Assert.Null(created.Template);
            Assert.Equal("ready", created.Status);
            Assert.Equal(1, createCalls);
        }
        else
        {
            Assert.False(await db.ProjectRepositories.AnyAsync());
            Assert.Equal(0, createCalls);
        }
    }
}
