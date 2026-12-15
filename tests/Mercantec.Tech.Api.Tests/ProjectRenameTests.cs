using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GitHubClassroomWorkflowTests
{
    [Fact]
    public async Task Project_rename_tracks_group_version_and_retains_a_custom_title()
    {
        var id = await SoloAsync();
        GroupProjectsController Projects(Guid caller) => new(db) { ControllerContext = As(caller).ControllerContext };
        var first = Read<ProjectCard>(await Projects(alice).Get(id, default));
        Assert.Equal("pending", first.GitStatus);
        Assert.Equal(Read<ProjectGitState>(await As(alice).ProjectGit(id, default)).Status, first.GitStatus);
        var edit = new EditGroupProject(first.Title, "", first.Version, GroupName: "Røde ravne", GroupVersion: first.GroupVersion);
        Assert.IsType<NotFoundResult>(await Projects(bob).Edit(id, edit, default));
        Assert.IsType<BadRequestResult>(await Projects(alice).Edit(id, edit with { Title = " " }, default));
        Assert.IsType<BadRequestObjectResult>(await Projects(alice).Edit(id, edit with { GroupName = "X\nY" }, default));
        Assert.IsType<NoContentResult>(await Projects(alice).Edit(id, edit, default));

        var renamed = Read<ProjectCard>(await Projects(teacher).Get(id, default));
        Assert.Equal("Røde ravne", renamed.GroupName);
        Assert.Equal("Røde ravne", renamed.Title);
        Assert.Equal(first.GroupVersion + 1, renamed.GroupVersion);
        Assert.IsType<ConflictObjectResult>(await Projects(teacher).Edit(id, edit with { Version = renamed.Version }, default));
        Assert.IsType<NoContentResult>(await Projects(teacher).Edit(id,
            new("Mit spil", "", renamed.Version, GroupName: "Blå ravne", GroupVersion: renamed.GroupVersion), default));
        var custom = Read<ProjectCard>(await Projects(alice).Get(id, default));
        Assert.Null(custom.GroupTitlePattern);
        Assert.IsType<NoContentResult>(await Projects(alice).Edit(id,
            new(custom.Title, "", custom.Version, GroupName: "Ørne", GroupVersion: custom.GroupVersion), default));
        var final = Read<ProjectCard>(await Projects(alice).Get(id, default));
        Assert.Equal("Ørne", final.GroupName);
        Assert.Equal("Mit spil", final.Title);
        Assert.Equal(first.PageCount, final.PageCount);
        Assert.Equal(first.Members, final.Members);
    }

    [Fact]
    public async Task Student_created_classroom_groups_cannot_take_a_name_already_in_the_assignment()
    {
        await db.LearningQuests.ExecuteUpdateAsync(s => s.SetProperty(q => q.SubmissionMode, "group"));
        await As(teacher).Save(quest, new(binding, null, AllowStudentGroups: true), default);
        var first = Read<GitHubClassroomAssignment>(await As(alice).CreateGroup(quest, new("Ravne", 7), default));
        await As(bob).CreateGroup(quest, new("Ugler", 8), default);
        var id = first.Enrollment!.GroupId!.Value;
        var projects = new GroupProjectsController(db) { ControllerContext = As(alice).ControllerContext };
        var card = Read<ProjectCard>(await projects.Get(id, default));
        var input = new EditGroupProject(card.Title, "", card.Version, GroupName: "  uGLER  ", GroupVersion: card.GroupVersion);
        var rejected = Assert.IsType<ConflictObjectResult>(await projects.Edit(id, input, default));
        Assert.Contains("group_name_taken", JsonSerializer.Serialize(rejected.Value));
        Assert.Equal("Ravne", (await db.LearningGroups.AsNoTracking().SingleAsync(g => g.Id == id)).Name);
        Assert.IsType<NoContentResult>(await projects.Edit(id, input with { GroupName = "Fugle" }, default));
    }

    private const string OriginalRepo = "web-solo-abc123";
    private const string OriginalFullName = ProjectGitDefaults.Organization + "/" + OriginalRepo;
    private const string Node = "R_kgDO1234";
    private int renameWrites;
    private string remoteName = OriginalRepo;
    private string? signedDescription;
    private bool rejectRename;
    private bool externalOwner;
    private bool? remotePrivate;
    private string? remoteVisibility;
    private Func<Task>? afterRead;

    private async Task<HttpResponseMessage> RenameGitHub(HttpRequestMessage req, CancellationToken ct)
    {
        var path = req.RequestUri!.AbsolutePath;
        if (path == "/repos/" + OriginalFullName) return Status(404);
        if (path == "/orgs/" + ProjectGitDefaults.Organization + "/repos")
        {
            var post = await req.Content!.ReadFromJsonAsync<JsonElement>(ct);
            signedDescription = post.GetProperty("description").GetString();
            remotePrivate = post.GetProperty("private").GetBoolean();
            remoteVisibility = remotePrivate.Value ? "private" : "public";
        }
        else if (path == "/graphql")
        {
            Assert.Equal(HttpMethod.Post, req.Method);
            var body = await req.Content!.ReadFromJsonAsync<JsonElement>(ct);
            Assert.Contains("updateRepository", body.GetProperty("query").GetString());
            var input = body.GetProperty("variables").GetProperty("input");
            Assert.Equal(Node, input.GetProperty("repositoryId").GetString());
            Assert.Equal(2, input.EnumerateObject().Count());
            renameWrites++;
            if (rejectRename) return Json(new { errors = new[] { new { type = "UNPROCESSABLE", message = "private detail" } } });
            remoteName = input.GetProperty("name").GetString()!;
            return Json(new { data = new { rename = new { repository = new { id = Node, name = remoteName } } } });
        }
        else if (path != "/repositories/99") return await ServeGitHub(req, ct);
        if (afterRead != null) await afterRead();
        return Json(new
        {
            id = 99L, node_id = Node, name = remoteName, full_name = $"{ProjectGitDefaults.Organization}/{remoteName}",
            owner = new { id = externalOwner ? 31L : ProjectGitDefaults.OrganizationId, login = ProjectGitDefaults.Organization },
            description = signedDescription, @private = remotePrivate, visibility = remoteVisibility
        });
    }

    private async Task<(Guid Id, Func<Guid, GitHubClassroomController> AsUser)> PrepareRenameAsync(bool isPublic = true)
    {
        var id = await SoloAsync();
        var client = new GitHubClassroomClient(new HttpClient(new Handler(RenameGitHub))
            { BaseAddress = new Uri("https://api.github.com/") }, protection);
        var org = ProjectGitService.Credential(await db.ClassroomBindings.SingleAsync(b => b.Id == binding));
        var remote = await client.ProvisionRepositoryAsync(org, OriginalRepo, null, !isPublic, id, null, default);
        db.ProjectRepositories.Add(new()
        {
            ProjectId = id, RepositoryId = remote.Id, BindingId = binding, ProvisionName = OriginalRepo, IsPublic = isPublic,
            FullName = remote.FullName, Url = remote.HtmlUrl, Version = 1, Status = "ready", TeamId = 123,
            ReadmeSha = "abc", ReadmeText = "Min README", PullRequestNumber = 3, PullRequestUrl = remote.HtmlUrl + "/pull/3"
        });
        await db.SaveChangesAsync();
        return (id, caller => new GitHubClassroomController(db, new CourseAccess(db), null!, client)
            { ControllerContext = As(caller).ControllerContext });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Only_members_and_teachers_can_rename_the_signed_project_twice_and_keep_links_and_history(bool isPublic)
    {
        var (id, asUser) = await PrepareRenameAsync(isPublic);
        var linkedWorkspace = await LegacyWorkspaceAsync(id, quest, 99);
        var historical = await LegacyWorkspaceAsync(id, Guid.NewGuid(), 101);
        var input = new RenameProjectRepository("web-ugler", OriginalFullName);
        Assert.IsType<NotFoundResult>(await asUser(bob).RenameRepository(id, input, default));
        var one = Read<ProjectGitState>(await asUser(alice).RenameRepository(id, input, default));
        Assert.Equal("Mercantec-GHC/web-ugler", one.FullName);
        Assert.True(one.CanRenameRepository);
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            asUser(teacher).RenameRepository(id, input, default))).StatusCode);
        var two = Read<ProjectGitState>(await asUser(teacher).RenameRepository(id, new("web-ravne", one.FullName!), default));
        Assert.Equal("Mercantec-GHC/web-ravne", two.FullName);
        Assert.Equal(2, renameWrites);
        var saved = await db.ProjectRepositories.AsNoTracking().SingleAsync();
        Assert.Equal(99, saved.RepositoryId);
        Assert.Equal(isPublic, saved.IsPublic);
        Assert.Equal(!isPublic, remotePrivate);
        Assert.Equal(123, saved.TeamId);
        Assert.Equal(OriginalRepo, saved.ProvisionName);
        Assert.Equal("Solo", (await db.LearningGroups.SingleAsync()).Name);
        Assert.Equal("abc", saved.ReadmeSha);
        Assert.Equal("Min README", saved.ReadmeText);
        Assert.Equal("https://github.com/Mercantec-GHC/web-ravne/pull/3", saved.PullRequestUrl);
        Assert.Equal(two.Url, (await db.ClassroomWorkspaces.SingleAsync(w => w.Id == linkedWorkspace.Id)).Url);
        Assert.Equal(historical.Url, (await db.ClassroomWorkspaces.SingleAsync(w => w.Id == historical.Id)).Url);
    }

    [Theory]
    [InlineData(true, true, "private")]
    [InlineData(false, false, "public")]
    [InlineData(true, false, "internal")]
    [InlineData(false, true, "internal")]
    [InlineData(true, null, "public")]
    public async Task Rename_refuses_mismatched_or_unconfirmed_visibility_without_writing(
        bool isPublic, bool? actualPrivate, string actualVisibility)
    {
        var (id, asUser) = await PrepareRenameAsync(isPublic);
        remotePrivate = actualPrivate;
        remoteVisibility = actualVisibility;
        var error = await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            asUser(alice).RenameRepository(id, new("web-ugler", OriginalFullName), default));
        Assert.Equal(409, error.StatusCode);
        Assert.Equal(0, renameWrites);
        var saved = await db.ProjectRepositories.AsNoTracking().SingleAsync();
        Assert.Equal(isPublic, saved.IsPublic);
        Assert.Equal(OriginalFullName, saved.FullName);
        Assert.Equal("ready", saved.Status);
    }

    [Fact]
    public async Task Rename_rejects_moved_unsigned_imported_paused_or_invalid_targets_without_writes()
    {
        var (id, asUser) = await PrepareRenameAsync();
        var change = new RenameProjectRepository("web-ugler", OriginalFullName);
        Task<IActionResult> Rename() => asUser(alice).RenameRepository(id, change, default);
        foreach (var name in new[] { "other/repo", "url?value", ".github", "web.git", new string('a', 101) })
            Assert.Equal(400, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
                asUser(alice).RenameRepository(id, change with { Name = name }, default))).StatusCode);
        externalOwner = true;
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(Rename)).StatusCode);
        externalOwner = false;
        signedDescription = null;
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(Rename)).StatusCode);
        await db.GroupProjects.ExecuteUpdateAsync(s => s.SetProperty(p => p.GitPaused, true));
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(Rename)).StatusCode);
        await db.GroupProjects.ExecuteUpdateAsync(s => s.SetProperty(p => p.GitPaused, false));
        await db.ProjectRepositories.ExecuteUpdateAsync(s => s.SetProperty(p => p.ProvisionName, (string?)null));
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(Rename)).StatusCode);
        Assert.Equal(0, renameWrites);
    }

    [Fact]
    public async Task Rename_updates_an_external_change_without_overwriting_it_and_recovers_from_a_name_collision()
    {
        var (id, asUser) = await PrepareRenameAsync();
        remoteName = "web-ny";
        var change = new RenameProjectRepository("web-ravne", OriginalFullName);
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            asUser(alice).RenameRepository(id, change, default))).StatusCode);
        Assert.Equal(0, renameWrites);
        var current = Read<ProjectGitState>(await asUser(alice).ProjectGit(id, default));
        Assert.Equal("Mercantec-GHC/web-ny", current.FullName);
        change = change with { ExpectedFullName = current.FullName! };
        rejectRename = true;
        var error = await Assert.ThrowsAsync<ClassroomGitHubException>(() => asUser(alice).RenameRepository(id, change, default));
        Assert.Equal(409, error.StatusCode);
        Assert.DoesNotContain("private detail", error.Message);
        rejectRename = false;
        Assert.Equal("Mercantec-GHC/web-ravne",
            Read<ProjectGitState>(await asUser(alice).RenameRepository(id, change, default)).FullName);
    }

    [Fact]
    public async Task Rename_rechecks_project_membership_after_the_remote_read_before_mutating()
    {
        var (id, asUser) = await PrepareRenameAsync();
        afterRead = () => db.LearningGroupMembers.Where(m => m.GroupId == id).ExecuteDeleteAsync();
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            asUser(alice).RenameRepository(id, new("web-ugler", OriginalFullName), default))).StatusCode);
        Assert.Equal(0, renameWrites);
    }
}
