using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GitHubClassroomWorkflowTests
{
    private async Task<ClassroomWorkspace> LegacyWorkspaceAsync(Guid projectId, Guid questId, long repositoryId)
    {
        if (questId != quest)
        {
            db.LearningQuests.Add(new() { Id = questId, HoldId = hold, Title = "Ældre quest", Published = true, SubmissionMode = "group" });
            await db.SaveChangesAsync();
        }
        await As(teacher).Save(questId, new(binding, null, Slug: $"old-{questId:N}"), default);
        var work = new ClassroomWorkspace
        {
            Id = Guid.NewGuid(), QuestId = questId, GroupId = projectId, OwnerKey = $"g:{projectId:N}",
            FullName = $"Mercantec-GHC/old-{repositoryId}", Url = $"https://github.com/Mercantec-GHC/old-{repositoryId}",
            TeamId = repositoryId + 100, RepositoryId = repositoryId, CreatedBySub = alice
        };
        db.ClassroomWorkspaces.Add(work);
        db.ClassroomEnrollments.Add(new()
        {
            Id = Guid.NewGuid(), QuestId = questId, WorkspaceId = work.Id, UserSub = alice, GitHubId = 7, Status = "active"
        });
        await db.SaveChangesAsync();
        return work;
    }

    [Fact]
    public async Task Legacy_import_only_adopts_the_explicit_choice_and_replays_without_duplicate_grants()
    {
        var id = await SoloAsync();
        var one = await LegacyWorkspaceAsync(id, quest, 200);
        var two = await LegacyWorkspaceAsync(id, Guid.NewGuid(), 201);
        Assert.True(await ProjectGitService.AttachLegacyAsync(db, id, two.Id, default));
        Assert.True(await ProjectGitService.AttachLegacyAsync(db, id, two.Id, default));
        Assert.False(await ProjectGitService.AttachLegacyAsync(db, id, one.Id, default));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.True(await ProjectGitService.AttachLegacyAsync(db, id, two.Id, default));
        Assert.False(await ProjectGitService.AttachLegacyAsync(db, id, one.Id, default));
        await db.SaveChangesAsync();
        var repo = await db.ProjectRepositories.SingleAsync();
        Assert.Equal(201, repo.RepositoryId);
        Assert.Equal(301, repo.TeamId);
        Assert.Equal(7, (await db.ProjectGitGrants.SingleAsync()).GitHubId);
        Assert.Equal(2, await db.ClassroomWorkspaces.CountAsync());
        Assert.Equal(0, createCalls);
    }

    [Fact]
    public async Task Legacy_import_rejects_another_group_and_a_repository_already_owned_by_another_project()
    {
        var first = await SoloAsync();
        var second = await SoloAsync();
        var one = await LegacyWorkspaceAsync(first, quest, 201);
        var two = await LegacyWorkspaceAsync(second, Guid.NewGuid(), 201);
        Assert.False(await ProjectGitService.AttachLegacyAsync(db, first, two.Id, default));
        Assert.True(await ProjectGitService.AttachLegacyAsync(db, first, one.Id, default));
        Assert.False(await ProjectGitService.AttachLegacyAsync(db, second, two.Id, default));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.False(await ProjectGitService.AttachLegacyAsync(db, second, two.Id, default));
        Assert.Equal(first, (await db.ProjectRepositories.SingleAsync()).ProjectId);
    }

    private ServiceProvider WorkerServices(Microsoft.Extensions.Configuration.IConfiguration? configuration = null) => new ServiceCollection()
        .AddDbContext<Mercantec.Tech.Api.Data.AppDbContext>(o => o.UseSqlite(connection))
        .AddScoped(_ => new GitHubClassroomClient(new HttpClient(new Handler(ServeGitHub))
            { BaseAddress = new Uri("https://fixture.invalid/") }, protection, configuration))
        .AddScoped<ProjectGitService>().BuildServiceProvider();

    [Fact]
    public async Task Global_pause_blocks_retries_without_a_git_policy_but_still_removes_stale_access()
    {
        var existing = await SoloAsync();
        await db.LearningQuests.ExecuteUpdateAsync(s => s.SetProperty(q => q.SubmissionMode, "group"));
        await As(teacher).Save(quest, new(binding, null, Slug: "pause"), default);
        await As(alice).Accept(quest, new(7, existing), default);
        var pending = await SoloAsync();
        Assert.Empty(await db.ProjectGitPolicies.ToArrayAsync());
        db.ProjectRepositories.Add(new()
        {
            ProjectId = pending, BindingId = binding, Status = "error", CheckedUtc = DateTimeOffset.UtcNow.AddHours(-1)
        });
        db.ProjectHoldSettings.Add(new()
        {
            HoldId = hold, TeacherSub = teacher, RequestId = Guid.NewGuid(), AllowEmpty = true, AutomationPaused = true
        });
        await db.SaveChangesAsync();
        await db.LearningGroupMembers.Where(m => m.GroupId == existing).ExecuteDeleteAsync();
        await using var container = WorkerServices();
        using var worker = new ProjectGitWorker(container.GetRequiredService<IServiceScopeFactory>(), NullLogger<ProjectGitWorker>.Instance);
        await worker.RunOnceAsync(default);
        Assert.Equal(1, createCalls);
        Assert.Equal(["member", "revoke"], grants);
        Assert.Null((await db.ProjectRepositories.AsNoTracking().SingleAsync(r => r.ProjectId == pending)).RepositoryId);
        await db.ProjectHoldSettings.ExecuteUpdateAsync(s => s.SetProperty(h => h.AutomationPaused, false));
        await worker.RunOnceAsync(default);
        Assert.Equal(2, createCalls);
        var old = await db.ProjectRepositories.AsNoTracking().SingleAsync(r => r.ProjectId == pending);
        Assert.NotNull(old.RepositoryId);
        Assert.False(old.IsPublic);
        Assert.True(repoPrivacy[old.RepositoryId.Value]);
        Assert.False(Read<ProjectGitState>(await As(teacher).ProjectGit(pending, default)).IsPublic);
    }

    [Fact]
    public async Task Resync_of_a_repository_made_private_on_GitHub_removes_public_listing_and_keeps_it_private_on_retry()
    {
        await db.LearningQuests.ExecuteUpdateAsync(q => q.SetProperty(x => x.SubmissionMode, "group"));
        await As(teacher).Save(quest, new(binding, null, Slug: "visibility", AllowStudentGroups: true), default);
        var created = Read<GitHubClassroomAssignment>(await As(alice).CreateGroup(quest, new("Ravne", 7), default));
        var project = created.Enrollment!.GroupId!.Value;
        var repo = Assert.Single(repoPrivacy);
        Assert.False(repo.Value);
        Assert.Single(await CatalogAsync());

        repoPrivacy[repo.Key] = true;
        db.ChangeTracker.Clear();
        var failed = Read<ProjectGitState>(await As(teacher).SyncProjectGit(project, null, default));
        Assert.Equal("error", failed.Status);
        Assert.False(failed.IsPublic);
        Assert.True((await db.ClassroomWorkspaces.AsNoTracking().SingleAsync()).IsPrivate);
        Assert.Empty(await CatalogAsync());

        db.ChangeTracker.Clear();
        var retry = Read<ProjectGitState>(await As(teacher).SyncProjectGit(project, null, default));
        Assert.False(retry.IsPublic);
        Assert.Equal("ready", (await db.ProjectRepositories.AsNoTracking().SingleAsync()).Status);
        Assert.True(repoPrivacy[repo.Key]);
        Assert.Equal(1, createCalls);
        Assert.Empty(await CatalogAsync());
    }

    [Fact]
    public async Task Renamed_repo_updates_all_matching_quest_links_but_preserves_unrelated_and_historical_links()
    {
        var groupId = await SoloAsync();
        await db.LearningQuests.ExecuteUpdateAsync(s => s.SetProperty(q => q.SubmissionMode, "group"));
        await As(teacher).Save(quest, new(binding, null, Slug: "rename"), default);
        await As(alice).Accept(quest, new(7, groupId), default);
        var original = await db.ClassroomWorkspaces.AsNoTracking().SingleAsync();
        var repo = original.RepositoryId!.Value;
        var shared = await LegacyWorkspaceAsync(groupId, Guid.NewGuid(), repo);
        var historical = await LegacyWorkspaceAsync(groupId, Guid.NewGuid(), repo + 100);
        var different = await LegacyWorkspaceAsync(await SoloAsync(), Guid.NewGuid(), repo);
        db.ChangeTracker.Clear();
        createdRepos[repo] = "nyt-navn";
        var project = Read<ProjectGitState>(await As(teacher).SyncProjectGit(groupId, null, default));
        Assert.Equal("Mercantec-GHC/nyt-navn", project.FullName);
        Assert.Equal("https://github.com/Mercantec-GHC/nyt-navn", project.Url);
        foreach (var id in new[] { original.Id, shared.Id })
        {
            var linked = await db.ClassroomWorkspaces.AsNoTracking().SingleAsync(w => w.Id == id);
            Assert.Equal(project.FullName, linked.FullName);
            Assert.Equal(project.Url, Read<GitHubClassroomRepositoryLink>(await As(teacher).Repository(id, default)).Url);
        }
        foreach (var old in new[] { historical, different })
            Assert.Equal(old.Url, (await db.ClassroomWorkspaces.AsNoTracking().SingleAsync(w => w.Id == old.Id)).Url);
        Assert.Equal(original.SubmissionId, (await db.ClassroomWorkspaces.AsNoTracking().SingleAsync(w => w.Id == original.Id)).SubmissionId);
        Assert.Equal(1, createCalls);
    }

    [Fact]
    public async Task Worker_resumes_unfinished_setup_and_revokes_only_the_managed_grant_after_transfer()
    {
        var project = await SoloAsync();
        await As(teacher).SetProjectPolicy(hold, new(binding, true, []), default);
        await using var container = WorkerServices();
        using var worker = new ProjectGitWorker(container.GetRequiredService<IServiceScopeFactory>(), NullLogger<ProjectGitWorker>.Instance);
        await worker.RunOnceAsync(default);
        await worker.RunOnceAsync(default);
        Assert.Equal(1, createCalls);
        Assert.Equal("ready", (await db.ProjectRepositories.AsNoTracking().SingleAsync()).Status);
        Assert.Empty(grants);
        await As(alice).SyncProjectGit(project, 7, default);
        await db.LearningGroupMembers.Where(m => m.GroupId == project).ExecuteDeleteAsync();
        await worker.RunOnceAsync(default);
        await worker.RunOnceAsync(default);
        Assert.Equal(["member", "revoke"], grants);
        Assert.Equal(1, createCalls);
    }

    [Fact]
    public async Task Project_files_require_project_access_before_and_after_the_read_even_for_public_repos()
    {
        var id = await SoloAsync();
        await As(teacher).SetProjectPolicy(hold, new(binding, true, []), default);
        await As(teacher).SyncProjectGit(id, null, default);
        Assert.IsType<NotFoundResult>(await As(bob).ProjectFiles(id, "src", default));
        Assert.IsType<NotFoundResult>(await As(bob).ProjectFile(id, "src/Code.cs", default));
        var folder = Read<ProjectGitDirectory>(await As(alice).ProjectFiles(id, "src", default));
        Assert.Equal("Code.cs", Assert.Single(folder.Entries).Name);
        Assert.Equal("OK", Read<ProjectGitFile>(await As(teacher).ProjectFile(id, "src/Code.cs", default)).Text);

        onFileRead = () => db.LearningGroupMembers.Where(m => m.GroupId == id).ExecuteDeleteAsync();
        Assert.IsType<NotFoundResult>(await As(alice).ProjectFile(id, "src/Code.cs", default));
        Assert.IsType<NotFoundResult>(await As(alice).ProjectFiles(id, "src", default));
    }

    [Fact]
    public async Task Private_project_files_require_a_linked_active_grant_for_students_but_not_for_teachers()
    {
        var id = await SoloAsync();
        await As(teacher).SetProjectPolicy(hold, new(binding, true, []), default);
        await As(teacher).SyncProjectGit(id, null, default);
        repoPrivacy[Assert.Single(createdRepos.Keys)] = true;
        await As(teacher).SyncProjectGit(id, null, default);
        Assert.False(Read<ProjectGitState>(await As(teacher).ProjectGit(id, default)).IsPublic);
        Assert.Equal(403, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            As(alice).ProjectFiles(id, "src", default))).StatusCode);
        Assert.Equal("OK", Read<ProjectGitFile>(await As(teacher).ProjectFile(id, "src/Code.cs", default)).Text);

        await As(alice).SyncProjectGit(id, 7, default);
        Assert.Single(Read<ProjectGitDirectory>(await As(alice).ProjectFiles(id, "src", default)).Entries);
        Assert.Equal("OK", Read<ProjectGitFile>(await As(alice).ProjectFile(id, "src/Code.cs", default)).Text);
        onFileRead = () => db.ProjectGitGrants.ExecuteUpdateAsync(s => s.SetProperty(g => g.Status, "invited"));
        Assert.IsType<NotFoundResult>(await As(alice).ProjectFile(id, "src/Code.cs", default));
        Assert.Equal(403, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            As(alice).ProjectFile(id, "src/Code.cs", default))).StatusCode);
        await db.ProjectGitGrants.ExecuteUpdateAsync(s => s.SetProperty(g => g.Status, "active"));
        await db.GitHubAccountProfiles.Where(p => p.UserSub == alice).ExecuteDeleteAsync();
        Assert.Equal(403, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            As(alice).ProjectFiles(id, "src", default))).StatusCode);
    }

    [Fact]
    public async Task Private_files_check_live_team_access_even_if_the_local_grant_is_still_active()
    {
        var id = await SoloAsync();
        await As(teacher).SetProjectPolicy(hold, new(binding, true, []), default);
        await As(alice).SyncProjectGit(id, 7, default);
        repoPrivacy[Assert.Single(createdRepos.Keys)] = true;
        await As(teacher).SyncProjectGit(id, null, default);
        Assert.Equal("active", (await db.ProjectGitGrants.SingleAsync()).Status);
        teamMembership = null;
        onFileRead = () => throw new InvalidOperationException("The private file must not be fetched.");
        Assert.Equal(403, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            As(alice).ProjectFile(id, "src/Code.cs", default))).StatusCode);
        teamMembership = "pending";
        Assert.Equal(403, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            As(alice).ProjectFiles(id, "src", default))).StatusCode);
        Assert.Single(Read<ProjectGitDirectory>(await As(teacher).ProjectFiles(id, "src", default)).Entries);
    }

    [Fact]
    public async Task Submission_commits_are_captured_once_per_revision()
    {
        var project = await SoloAsync();
        await As(teacher).SetProjectPolicy(hold, new(binding, true, []), default);
        await As(alice).SyncProjectGit(project, 7, default);
        var head = new string('a', 40);
        var client = new GitHubClassroomClient(new HttpClient(new Handler(async (request, ct) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/commits")) return Json(new[] { new { sha = head } });
            return await ServeGitHub(request, ct);
        })) { BaseAddress = new Uri("https://fixture.invalid/") }, protection);
        var first = new SubmissionRevision();
        var second = new SubmissionRevision();
        Assert.True(await ProjectGitService.CaptureCommitAsync(db, client, project, first, default));
        Assert.EndsWith(head, first.GitHubCommitUrl);
        head = new string('b', 40);
        Assert.True(await ProjectGitService.CaptureCommitAsync(db, client, project, first, default));
        Assert.True(await ProjectGitService.CaptureCommitAsync(db, client, project, second, default));
        Assert.EndsWith(head, second.GitHubCommitUrl);
        Assert.NotEqual(first.GitHubCommitUrl, second.GitHubCommitUrl);
    }

    private async Task<Guid> SoloAsync()
    {
        var group = new LearningGroup { Id = Guid.NewGuid(), Name = "Solo", HoldId = hold };
        group.Members.Add(new() { MembershipId = await db.Memberships.Where(m => m.UserSub == alice).Select(m => m.Id).SingleAsync() });
        db.LearningGroups.Add(group);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return group.Id;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Mercantec-GHC/starter")]
    public async Task Managing_teacher_can_choose_once_without_joining_the_group_or_obtaining_a_git_grant(string? template)
    {
        var id = await SoloAsync();
        var input = new SaveProjectGitPolicy(binding, true, ["Mercantec-GHC/starter"]);
        var settings = Read<SaveProjectGitPolicy>(await As(teacher).SetProjectPolicy(hold, input, default));
        var state = Read<ProjectGitState>(await As(teacher).ProjectGit(id, default));
        Assert.True(state.CanEdit);
        Assert.Equal("choice", state.Status);
        var selected = Read<ProjectGitState>(await As(teacher).ChooseProjectGit(id, new(template, settings.Version), default));
        Assert.Equal(template, selected.Template);
        Assert.NotNull(selected.TeacherChoiceUtc);
        await As(teacher).ChooseProjectGit(id, new(template, settings.Version), default);
        Assert.Equal(1, createCalls);
        var log = await db.ProjectGitInterventions.SingleAsync();
        Assert.Equal("choice", log.Action);
        Assert.Equal(teacher, log.TeacherSub);
        Assert.Equal(selected.TeacherChoiceUtc, log.ConfirmedUtc);
        Assert.Empty(await db.ProjectGitGrants.ToArrayAsync());
        Assert.DoesNotContain(await db.LearningGroupMembers.Select(m => m.Membership.UserSub).ToArrayAsync(), sub => sub == teacher);
        Assert.IsType<NotFoundResult>(await As(teacher).SyncProjectGit(id, 9L, default));
        var conflict = await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            As(teacher).ChooseProjectGit(id, new(template == null ? "Mercantec-GHC/starter" : null, settings.Version), default));
        Assert.Equal(409, conflict.StatusCode);
    }

    [Fact]
    public async Task Only_offered_choices_can_win_and_a_later_policy_change_never_replaces_the_group_repository()
    {
        var id = await SoloAsync();
        var input = new SaveProjectGitPolicy(binding, true, ["Mercantec-GHC/starter"]);
        Assert.IsType<NotFoundResult>(await As(alice).SetProjectPolicy(hold, input, default));
        var settings = Read<SaveProjectGitPolicy>(await As(teacher).SetProjectPolicy(hold, input, default));
        Assert.IsType<NotFoundResult>(await As(bob).ProjectGit(id, default));
        Assert.IsType<NotFoundResult>(await As(bob).ProjectReadme(id, default));
        Assert.IsType<NotFoundResult>(await As(bob).UpdateProjectReadme(id, new(null, "main", "text"), default));
        var first = Read<ProjectGitState>(await As(alice).ProjectGit(id, default));
        Assert.Equal("choice", first.Status);
        Assert.Equal("README.md", Assert.Single(Assert.Single(first.Templates).Files));
        var bad = await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            As(alice).ChooseProjectGit(id, new("Mercantec-GHC/other", settings.Version), default));
        Assert.Equal(400, bad.StatusCode);
        var selected = Read<ProjectGitState>(await As(alice).ChooseProjectGit(id, new(null, settings.Version), default));
        Assert.Equal("access", selected.Status);
        var repeated = Read<ProjectGitState>(await As(alice).ChooseProjectGit(id, new(null, settings.Version), default));
        Assert.Equal(selected.Url, repeated.Url);
        var conflict = await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            As(alice).ChooseProjectGit(id, new("Mercantec-GHC/starter", settings.Version), default));
        Assert.Equal(409, conflict.StatusCode);
        await As(teacher).SetProjectPolicy(hold, settings with { AllowEmpty = false }, default);
        await As(alice).SyncProjectGit(id, 7, default);
        Assert.Equal(1, createCalls);
        Assert.Null((await db.ProjectRepositories.SingleAsync()).Template);
        Assert.Equal(7, (await db.ProjectGitGrants.SingleAsync()).GitHubId);
        await db.LearningGroupMembers.Where(m => m.GroupId == id).ExecuteDeleteAsync();
        Assert.IsType<NotFoundResult>(await As(alice).ProjectGit(id, default));
        await As(teacher).SyncProjectGit(id, null, default);
        Assert.Empty(await db.ProjectGitGrants.ToArrayAsync());
        Assert.Equal("revoke", grants.Last());
    }

    [Fact]
    public async Task Paused_hold_does_not_create_new_repos_and_only_a_verified_account_gets_team_access()
    {
        var id = await SoloAsync();
        var settings = Read<SaveProjectGitPolicy>(await As(teacher).SetProjectPolicy(hold, new(binding, true, []), default));
        var paused = Read<SaveProjectGitPolicy>(await As(teacher).PauseProjectGit(hold, true, settings.Version, default));
        Assert.Equal("paused", Read<ProjectGitState>(await As(alice).ProjectGit(id, default)).Status);
        await Assert.ThrowsAsync<ClassroomGitHubException>(() => As(alice).SyncProjectGit(id, 7, default));
        Assert.Equal(0, createCalls);
        await As(teacher).PauseProjectGit(hold, false, paused.Version, default);
        await Assert.ThrowsAsync<ClassroomGitHubException>(() => As(alice).SyncProjectGit(id, 8, default));
        Assert.Empty(grants);
        var state = Read<ProjectGitState>(await As(alice).SyncProjectGit(id, 7, default));
        Assert.Equal("ready", state.Status);
        Assert.Equal(1, createCalls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Moved_student_can_accept_the_same_group_quest_without_losing_history_or_previous_revocation(bool revokeFirst)
    {
        await db.LearningQuests.ExecuteUpdateAsync(s => s.SetProperty(q => q.SubmissionMode, "group"));
        await As(teacher).Save(quest, new(binding, null, Slug: "transfer"), default);
        var source = await SoloAsync();
        var target = Guid.NewGuid();
        var aliceMembership = await db.Memberships.Where(m => m.UserSub == alice).Select(m => m.Id).SingleAsync();
        var bobMembership = await db.Memberships.Where(m => m.UserSub == bob).Select(m => m.Id).SingleAsync();
        db.LearningGroups.Add(new LearningGroup
        {
            Id = target, Name = "Team B", HoldId = hold, Members = [new() { MembershipId = bobMembership }]
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var original = Read<GitHubClassroomAssignment>(await As(alice).Accept(quest, new(7, source), default)).Enrollment!;
        var destination = Read<GitHubClassroomAssignment>(await As(bob).Accept(quest, new(8, target), default)).Enrollment!;
        var old = await db.ClassroomWorkspaces.AsNoTracking().SingleAsync(w => w.GroupId == source);
        var next = await db.ClassroomWorkspaces.AsNoTracking().SingleAsync(w => w.GroupId == target);
        Assert.NotEqual(old.RepositoryId, next.RepositoryId);
        Assert.NotEqual(old.TeamId, next.TeamId);
        Assert.NotEqual(original.SubmissionId, destination.SubmissionId);
        var revisionId = Guid.NewGuid();
        db.SubmissionRevisions.Add(new()
        {
            Id = revisionId, SubmissionId = original.SubmissionId!.Value, Number = 1, SubmittedBySub = alice,
            SubmittedAtUtc = DateTimeOffset.UtcNow, Text = "Før gruppeskift",
            Participants = [new() { MembershipId = aliceMembership, UserSub = alice, DisplayName = "Elev 7" }]
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // No joining a different team through a replay of the invitation.
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            As(alice).Accept(quest, new(7, target), default))).StatusCode);
        await db.LearningGroupMembers.Where(m => m.GroupId == source && m.MembershipId == aliceMembership).ExecuteDeleteAsync();
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            As(alice).JoinGroup(quest, target, new(7), default))).StatusCode);
        Assert.IsType<NotFoundResult>(await As(alice).Repository(old.Id, default));
        Assert.Equal(2, teamChanges.Count);

        db.LearningGroupMembers.Add(new() { GroupId = target, MembershipId = aliceMembership });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        if (revokeFirst) await As(teacher).SyncProjectGit(source, null, default);
        db.ChangeTracker.Clear();
        var moved = Read<GitHubClassroomAssignment>(await As(alice).Accept(quest, new(7, target), default)).Enrollment!;
        Assert.Equal("active", moved.Status);
        Assert.Equal(target, moved.GroupId);
        Assert.Equal(destination.RepositoryUrl, moved.RepositoryUrl);
        Assert.Equal(destination.SubmissionId, moved.SubmissionId);
        if (!revokeFirst) await As(teacher).SyncProjectGit(source, null, default);
        db.ChangeTracker.Clear();
        var replay = Read<GitHubClassroomAssignment>(await As(alice).Accept(quest, new(7, target), default)).Enrollment!;
        Assert.Equal(moved.Id, replay.Id);
        Assert.Equal("active", replay.Status);
        Assert.Equal(2, createCalls);
        Assert.Equal(4, teamChanges.Count);
        Assert.Contains((old.TeamId!.Value, "student-7", "revoke"), teamChanges);
        Assert.Contains((next.TeamId!.Value, "student-7", "member"), teamChanges);
        Assert.DoesNotContain(teamChanges, change => change.Team == next.TeamId && change.Action == "revoke");
        Assert.IsType<NotFoundResult>(await As(alice).Repository(old.Id, default));
        Assert.Equal(next.Url, Read<GitHubClassroomRepositoryLink>(await As(alice).Repository(next.Id, default)).Url);
        Assert.Equal(original.SubmissionId, (await db.ClassroomWorkspaces.SingleAsync(w => w.Id == old.Id)).SubmissionId);
        var historical = await db.SubmissionRevisions.Include(r => r.Participants).SingleAsync(r => r.Id == revisionId);
        Assert.Equal(original.SubmissionId, historical.SubmissionId);
        Assert.Equal("Før gruppeskift", historical.Text);
        Assert.Equal(alice, Assert.Single(historical.Participants).UserSub);
        Assert.Equal(2, await db.QuestSubmissions.CountAsync());
        Assert.Equal(target, (await db.ProjectGitGrants.SingleAsync(g => g.UserSub == alice)).ProjectId);
    }

    [Fact]
    public async Task A_different_verified_account_is_rejected_before_reservation_and_a_failed_choice_can_be_repaired()
    {
        var groupId = await SoloAsync();
        await db.LearningQuests.ExecuteUpdateAsync(s => s.SetProperty(q => q.SubmissionMode, "group"));
        await As(teacher).Save(quest, new(binding, null, Slug: "accounts"), default);
        await As(teacher).SetProjectPolicy(hold, new(binding, true, []), default);
        await As(alice).SyncProjectGit(groupId, 7, default);
        db.GitHubAccountProfiles.Add(new() { UserSub = alice, GitHubId = 70, AuthLogin = "other-verified" });
        await db.SaveChangesAsync();
        linked[alice] = 70;
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            As(alice).Accept(quest, new(70, groupId), default))).StatusCode);
        Assert.Empty(await db.ClassroomEnrollments.ToArrayAsync());
        Assert.Empty(await db.ClassroomWorkspaces.ToArrayAsync());
        Assert.Single(teamChanges);

        // A reservation persisted by an earlier release may already have the wrong account.
        var id = Guid.NewGuid();
        db.ClassroomEnrollments.Add(new()
        {
            Id = id, QuestId = quest, UserSub = alice, GitHubId = 70, Status = "failed",
            Workspace = new()
            {
                Id = Guid.NewGuid(), QuestId = quest, GroupId = groupId, OwnerKey = $"g:{groupId:N}",
                CreatedBySub = alice, RepositoryName = "reserved", IsPrivate = true
            }
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        linked[alice] = 7;
        var repaired = Read<GitHubClassroomAssignment>(await As(alice).Accept(quest, new(7, groupId), default)).Enrollment!;
        Assert.Equal(id, repaired.Id);
        Assert.Equal(7, repaired.GitHubId);
        Assert.Equal("active", repaired.Status);
        Assert.Equal(1, createCalls);
        Assert.Single(await db.ClassroomEnrollments.ToArrayAsync());
        Assert.All(teamChanges, change => Assert.Equal("student-7", change.Login));
    }

    [Fact]
    public async Task Three_group_quests_share_one_team_and_repository_but_have_separate_submissions()
    {
        var id = await SoloAsync();
        var quests = new[] { quest, Guid.NewGuid(), Guid.NewGuid() };
        await db.LearningQuests.ExecuteUpdateAsync(u => u.SetProperty(q => q.SubmissionMode, "group"));
        foreach (var q in quests.Skip(1))
            db.LearningQuests.Add(new() { Id = q, HoldId = hold, Title = "Gruppequest", Published = true, SubmissionMode = "group" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        foreach (var q in quests)
        {
            await As(teacher).Save(q, new(binding, null, Slug: $"quest-{q:N}"), default);
            await As(alice).Accept(q, new(7, id), default);
        }
        var spaces = await db.ClassroomWorkspaces.ToArrayAsync();
        Assert.Equal(3, spaces.Length);
        Assert.Single(spaces.Select(s => s.TeamId).Distinct());
        Assert.Single(spaces.Select(s => s.RepositoryId).Distinct());
        Assert.Equal(3, spaces.Select(s => s.SubmissionId).Distinct().Count());
        Assert.Equal(1, createCalls);
        Assert.Single(await db.ProjectRepositories.ToArrayAsync());
        Assert.Single(await db.ProjectGitGrants.ToArrayAsync());
    }
}
