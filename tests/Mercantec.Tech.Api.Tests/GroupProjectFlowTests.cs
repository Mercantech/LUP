using System.Security.Claims;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GroupProjectFlowTests : IAsyncLifetime
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private AppDbContext db = null!;
    private readonly Guid teacher = Guid.NewGuid(), otherTeacher = Guid.NewGuid(), hold = Guid.NewGuid(), otherHold = Guid.NewGuid();
    private readonly Guid ali = Guid.NewGuid(), maja = Guid.NewGuid(), noor = Guid.NewGuid();
    private readonly Guid aliId = Guid.NewGuid(), majaId = Guid.NewGuid(), noorId = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        await connection.OpenAsync();
        db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        db.Hold.AddRange(
            new Hold { Id = hold, Name = "H1", Forloeb = new() { Id = Guid.NewGuid(), Name = "A", CreatedBySub = teacher } },
            new Hold { Id = otherHold, Name = "H2", Forloeb = new() { Id = Guid.NewGuid(), Name = "B", CreatedBySub = otherTeacher } });
        db.Memberships.AddRange(
            new Membership { Id = aliId, HoldId = hold, UserSub = ali, DisplayName = "Ali" },
            new Membership { Id = majaId, HoldId = hold, UserSub = maja, DisplayName = "Maja" },
            new Membership { Id = noorId, HoldId = hold, UserSub = noor, DisplayName = "Noor" });
        db.ProfileNames.Add(new() { UserSub = teacher, DisplayName = "Underviser" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    public async Task DisposeAsync() { await db.DisposeAsync(); await connection.DisposeAsync(); }

    private T As<T>(T controller, Guid user) where T : ControllerBase
    {
        var claims = new List<Claim> { new("sub", user.ToString()) };
        if (user == teacher || user == otherTeacher) claims.Add(new(ClaimTypes.Role, "Underviser"));
        controller.ControllerContext = new() { HttpContext = new DefaultHttpContext { User = new(new ClaimsIdentity(claims, "test")) } };
        return controller;
    }

    private GroupProjectsController Projects(Guid subject) => As(new GroupProjectsController(db), subject);
    private NotionGroupsController Groups() => As(new NotionGroupsController(db, new(db)), teacher);
    private static T Value<T>(IActionResult result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);
    private async Task<NotionGroupView> Create(string name, params Guid[] members) =>
        Value<NotionGroupView>(await Groups().Create(hold, new(name, members, RequestId: Guid.NewGuid(), Repository: new(null, 0)), default));

    [Fact]
    public async Task Both_group_entry_points_reuse_the_same_request_and_solo_project_even_after_a_rename()
    {
        var key = Guid.NewGuid();
        var request = new SaveNotionGroup("Solo", [noorId], RequestId: key, Repository: new(null, 0));
        var first = Value<NotionGroupView>(await Groups().Create(hold, request, default));
        db.ChangeTracker.Clear();
        var retried = Value<NotionGroupView>(await Groups().Create(hold, request, default));
        var direct = As(new GroupsController(db, new(db)), teacher);
        var third = Value<LearningGroupView>(await direct.Create(new(hold, "Solo", [noorId], RequestId: key, Repository: new(null, 0)), default));
        Assert.Equal(first.Id, retried.Id);
        Assert.Equal(first.Id, third.Id);
        Assert.IsType<ConflictObjectResult>(await Groups().Create(hold, request with { Name = "Ændret" }, default));
        var edited = Value<NotionGroupView>(await Groups().Update(hold, first.Id, new("Nyt navn", [noorId], first.Version), default));
        Assert.Equal(first.Id, edited.Id);
        var card = Value<ProjectCard>(await Projects(noor).Get(first.Id, default));
        Assert.Equal(first.Id, card.Id);
        Assert.Equal("Nyt navn", card.GroupName);
        Assert.Equal(["Noor"], card.Members);
        Assert.Equal(2, card.PageCount);
        Assert.True(card.CanEdit);
        Assert.False(card.CanManage);
        Assert.Null(card.CoverId);
        Assert.Equal("setup", card.GitStatus);
        Assert.Single(await db.GroupProjects.ToArrayAsync());
        Assert.Single(await db.Notebooks.Where(n => n.ProjectId == first.Id).ToArrayAsync());
    }

    [Fact]
    public async Task Batch_persists_all_or_none_and_does_not_duplicate_projects_on_replay()
    {
        var batch = new SaveNotionGroupBatch([new("Solo", [noorId]), new("Par", [aliId, majaId])], RequestId: Guid.NewGuid(), Repository: new(null, 0));
        var invalid = batch with { Groups = [new("Solo", [noorId]), new("Par", [aliId, Guid.NewGuid()])] };
        Assert.IsType<BadRequestObjectResult>(await Groups().CreateBatch(hold, invalid, default));
        Assert.Empty(await db.LearningGroups.ToArrayAsync());
        Assert.Empty(await db.GroupProjects.ToArrayAsync());
        var groups = Value<NotionGroupView[]>(await Groups().CreateBatch(hold, batch, default));
        db.ChangeTracker.Clear();
        var again = Value<NotionGroupView[]>(await Groups().CreateBatch(hold, batch, default));
        Assert.Equal(groups.Select(g => g.Id), again.Select(g => g.Id));
        Assert.Equal(2, await db.GroupProjects.CountAsync());
        Assert.Equal(2, await db.Notebooks.CountAsync(n => n.ProjectId != null));
        Assert.Equal(3, await db.NotebookDocuments.CountAsync(d => d.ProjectMembershipId != null));
        var board = Value<GroupProjectBoard>(await Projects(teacher).List(hold, default));
        Assert.True(board.CanManage);
        Assert.Empty(board.Ungrouped);
        Assert.Equal(2, board.Projects.Length);
        Assert.Equal(groups[1].Id, Assert.Single(Value<GroupProjectBoard>(await Projects(ali).List(null, default)).Projects).Id);
        Assert.IsType<NotFoundResult>(await Projects(noor).Get(groups[1].Id, default));
        Assert.IsType<NotFoundResult>(await Projects(otherTeacher).List(hold, default));
        Assert.IsType<NotFoundResult>(await Projects(otherTeacher).Get(groups[0].Id, default));
        Assert.IsType<NotFoundResult>(await Projects(noor).Edit(groups[1].Id, new("Andet", "", 0), default));
    }

    [Fact]
    public async Task Moving_members_immediately_changes_access_and_preserves_project_content_and_member_pages()
    {
        var pair = await Create("Projekt", aliId, majaId);
        var solo = await Create("Projekt", noorId);
        Assert.NotEqual(pair.Id, solo.Id);
        var board = Value<GroupProjectBoard>(await Projects(teacher).List(hold, default));
        Assert.Equal(2, board.Projects.Length);
        var card = Value<ProjectCard>(await Projects(ali).Get(pair.Id, default));
        var edit = new EditGroupProject("Fælles titel", "Før skift", card.Version);
        Assert.IsType<NoContentResult>(await Projects(ali).Edit(pair.Id, edit, default));
        Assert.IsType<ConflictObjectResult>(await Projects(maja).Edit(pair.Id, edit, default));
        Assert.IsType<ConflictObjectResult>(await Groups().Delete(hold, pair.Id, pair.Version, default));
        await Groups().Update(hold, pair.Id, new(pair.Name, [majaId], pair.Version), default);
        await Groups().Update(hold, solo.Id, new(solo.Name, [aliId, noorId], solo.Version), default);
        db.ChangeTracker.Clear();
        Assert.IsType<NotFoundResult>(await Projects(ali).Get(pair.Id, default));
        Assert.IsType<NotFoundResult>(await Projects(ali).Edit(pair.Id, edit, default));
        Assert.Equal(solo.Id, Assert.Single(Value<GroupProjectBoard>(await Projects(ali).List(hold, default)).Projects).Id);
        var original = Value<ProjectCard>(await Projects(maja).Get(pair.Id, default));
        Assert.Equal("Før skift", original.Description);
        Assert.Equal(["Maja"], original.Members);
        Assert.True(await db.NotebookDocuments.AnyAsync(d => d.Notebook!.ProjectId == pair.Id &&
            d.ProjectMembershipId == aliId && d.ProjectMemberLeft));
    }

    [Fact]
    public async Task A_single_project_can_be_archived_and_restored_only_by_its_teacher()
    {
        var group = await Create("Atlas", aliId);
        var card = Value<ProjectCard>(await Projects(ali).Get(group.Id, default));
        var book = await db.Notebooks.SingleAsync(n => n.ProjectId == group.Id);
        var liveHash = book.ProjectAccessHash;
        var archive = new ProjectSwitch(true, card.Version);
        Assert.IsType<NotFoundResult>(await Projects(ali).Archive(group.Id, archive, default));
        Assert.IsType<NotFoundResult>(await Projects(otherTeacher).Archive(group.Id, archive, default));
        Assert.IsType<NoContentResult>(await Projects(teacher).Archive(group.Id, archive, default));
        Assert.NotEqual(liveHash, book.ProjectAccessHash);
        Assert.IsType<NotFoundResult>(await Projects(ali).Get(group.Id, default));
        Assert.IsType<ConflictObjectResult>(await Projects(teacher).Archive(group.Id, archive, default));
        var row = Assert.Single(Value<GroupProjectBoard>(await Projects(teacher).List(hold, default)).Archived!);
        Assert.IsType<NoContentResult>(await Projects(teacher).Archive(row.Id, new(false, row.Version), default));
        Assert.Equal(group.Id, Value<ProjectCard>(await Projects(ali).Get(group.Id, default)).Id);
        Assert.Equal(book.Id, (await db.Notebooks.SingleAsync(n => n.ProjectId == group.Id)).Id);
    }

    [Fact]
    public async Task Archive_of_one_group_set_does_not_hide_the_other_project_and_restore_keeps_the_same_id()
    {
        var sets = As(new GroupSetsController(db, new(db)), teacher);
        var first = Value<GroupSetView>(await sets.Create(hold, new("Mandag"), default));
        var second = Value<GroupSetView>(await sets.Create(hold, new("Tirsdag"), default));
        var a = Value<NotionGroupView>(await Groups().Create(hold, new("Gruppe", [aliId], GroupSetId: first.Id, Repository: new(null, 0)), default));
        var b = Value<NotionGroupView>(await Groups().Create(hold, new("Gruppe", [aliId], GroupSetId: second.Id, Repository: new(null, 0)), default));
        Assert.Equal(2, Value<GroupProjectBoard>(await Projects(ali).List(null, default)).Projects.Length);
        var archived = Value<GroupSetView>(await sets.Update(hold, first.Id, new(first.Name, true, first.Version), default));
        Assert.IsType<NotFoundResult>(await Projects(ali).Get(a.Id, default));
        Assert.Equal(b.Id, Assert.Single(Value<GroupProjectBoard>(await Projects(ali).List(null, default)).Projects).Id);
        Assert.True(await db.GroupProjects.AnyAsync(p => p.Id == a.Id));
        await sets.Update(hold, first.Id, new(first.Name, false, archived.Version), default);
        Assert.Equal(a.Id, Value<ProjectCard>(await Projects(ali).Get(a.Id, default)).Id);
    }

    [Fact]
    public async Task Only_a_teacher_can_link_courses_on_the_same_hold_and_unpublished_content_is_hidden()
    {
        var web = new TeachingCourse { Id = Guid.NewGuid(), HoldId = hold, Title = "Web", Published = true, LearningObjectives = "CSS" };
        var design = new TeachingCourse { Id = Guid.NewGuid(), HoldId = hold, Title = "Design", Published = true };
        var draft = new TeachingCourse { Id = Guid.NewGuid(), HoldId = hold, Title = "Kladde" };
        var foreign = new TeachingCourse { Id = Guid.NewGuid(), HoldId = otherHold, Title = "Andet hold", Published = true };
        db.TeachingCourses.AddRange(web, design, draft, foreign);
        var quest = new LearningQuest { Id = Guid.NewGuid(), HoldId = hold, Title = "CSS", SubmissionMode = "group", Published = true };
        db.LearningQuests.Add(quest);
        db.TeachingCourseResources.Add(new() { CourseId = web.Id, Kind = "quest", ResourceId = quest.Id });
        await db.SaveChangesAsync();
        var group = await Create("Hold", majaId);
        var initial = Value<ProjectCard>(await Projects(teacher).Get(group.Id, default));
        Assert.True(initial.CanManage);
        Assert.DoesNotContain(initial.Courses, c => c.Selected || c.Id == foreign.Id);
        Assert.Equal(4, initial.Quests.Length);
        Assert.All(initial.Quests, q => Assert.NotNull(q.ProjectRequirement));
        var request = new EditGroupProject("Webprojekt", "CSS", initial.Version, [web.Id, design.Id, draft.Id]);
        Assert.IsType<ForbidResult>(await Projects(maja).Edit(group.Id, request, default));
        Assert.IsType<BadRequestObjectResult>(await Projects(teacher).Edit(group.Id, request with { CourseIds = [foreign.Id] }, default));
        Assert.IsType<NoContentResult>(await Projects(teacher).Edit(group.Id, request, default));
        var visible = Value<ProjectCard>(await Projects(maja).Get(group.Id, default));
        Assert.Equal(2, visible.Courses.Length);
        Assert.All(visible.Courses, c => Assert.True(c.Selected));
        Assert.DoesNotContain(visible.Courses, c => c.Id == draft.Id);
        Assert.Equal("CSS", visible.Courses.Single(c => c.Id == web.Id).Goals);
        Assert.Equal(quest.Id, Assert.Single(visible.Quests, q => q.ProjectRequirement == null).Id);
        Assert.Equal(["Ali", "Noor"], Value<GroupProjectBoard>(await Projects(teacher).List(hold, default)).Ungrouped);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Legacy_preview_is_read_only_and_import_replays_without_duplicate_projects_or_repositories(bool existingRepo)
    {
        var group = await Create("Ældre gruppe", aliId);
        // Model a pre-migration installation by removing only the newly introduced aggregate.
        db.ChangeTracker.Clear();
        await db.GroupProjects.Where(g => g.Id == group.Id).ExecuteDeleteAsync();
        var selection = new ProjectImportSelection([], []);
        if (existingRepo)
        {
            var quest = Guid.NewGuid();
            var binding = Guid.NewGuid();
            var workspace = Guid.NewGuid();
            db.LearningQuests.Add(new() { Id = quest, HoldId = hold, Title = "Tidligere projekt", SubmissionMode = "group" });
            db.ClassroomBindings.Add(new() { Id = binding, HoldId = hold, TeacherSub = teacher, OrganizationId = 9, Login = "school" });
            db.ClassroomAssignments.Add(new() { QuestId = quest, BindingId = binding, Slug = "projekt", InviteToken = "fixture" });
            db.ClassroomWorkspaces.Add(new() { Id = workspace, QuestId = quest, GroupId = group.Id, CreatedBySub = ali,
                OwnerKey = $"g:{group.Id:N}", RepositoryId = 42, TeamId = 43, FullName = "school/gammel", Url = "https://github.com/school/gammel" });
            await db.SaveChangesAsync();
            selection.Repositories.Add(group.Id, workspace);
        }
        Assert.IsType<NotFoundResult>(await Projects(ali).Preview(hold, default));
        Assert.IsType<NotFoundResult>(await Projects(otherTeacher).Import(hold, selection, default));
        var before = Value<ProjectImportPreview>(await Projects(teacher).Preview(hold, default));
        Assert.False(Assert.Single(before.Groups).Created);
        Assert.Equal(existingRepo ? 1 : 0, before.Groups[0].Repos.Length);
        Assert.Empty(await db.GroupProjects.ToArrayAsync());
        Assert.Equal(1, Value<GroupProjectBoard>(await Projects(teacher).List(hold, default)).MissingProjects);
        for (var i = 0; i < 2; i++)
        {
            db.ChangeTracker.Clear();
            Assert.IsType<NoContentResult>(await Projects(teacher).Import(hold, selection, default));
        }
        var after = Value<ProjectImportPreview>(await Projects(teacher).Preview(hold, default));
        var row = Assert.Single(after.Groups);
        Assert.True(row.Created);
        Assert.Equal(!existingRepo, row.Paused);
        Assert.Equal(existingRepo ? 42L : (long?)null, row.CurrentRepo);
        Assert.Equal(existingRepo ? 1 : 0, await db.ProjectRepositories.CountAsync());
        Assert.Single(await db.GroupProjects.ToArrayAsync());
        Assert.Single(await db.Notebooks.Where(n => n.ProjectId == group.Id).ToArrayAsync());
        Assert.Equal(2, after.PreviousRuns);
        if (!existingRepo)
        {
            Assert.IsType<NoContentResult>(await Projects(teacher).Import(hold, new([], [group.Id]), default));
            Assert.False((await db.GroupProjects.AsNoTracking().SingleAsync()).GitPaused);
        }
    }
}
