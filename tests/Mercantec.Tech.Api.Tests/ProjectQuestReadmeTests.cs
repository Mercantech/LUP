using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GitHubClassroomWorkflowTests
{
    private sealed class ReadmeSource
    {
        public string Sha { get; set; } = new('a', 40);
        public string Text { get; set; } = "# Projekt";
        public bool Merged { get; set; }
        public bool Deleted { get; set; }
        public string? Proposal { get; set; }
        public bool LoseResponse { get; init; }
        public GitHubClassroomClient Client { get; set; } = null!;
    }

    private static string ProjectWords(int count) =>
        string.Join(" ", Enumerable.Range(1, count).Select(i => $"projektord{i}"));

    private async Task<(Guid Id, ProjectGitService Git)> ReadmeProjectAsync(ReadmeSource source, bool template = false)
    {
        var id = await SoloAsync();
        db.ProjectRepositories.Add(new()
        {
            ProjectId = id, BindingId = binding, Status = "ready", RepositoryId = 25,
            IsPublic = true, FullName = "Mercantec-GHC/gruppe", Url = "https://github.com/Mercantec-GHC/gruppe",
            DefaultBranch = "main", Template = template ? "Mercantec-GHC/starter" : null
        });
        await db.SaveChangesAsync();
        var handler = new Handler(async (request, ct) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/repositories/25")
                return Json(new
                {
                    id = 25, name = "gruppe", full_name = "Mercantec-GHC/gruppe",
                    owner = new { id = 147827278, login = "Mercantec-GHC" },
                    @private = false, visibility = "public", default_branch = "main"
                });
            if (path.EndsWith("/commits/main")) return Json(new { sha = source.Sha });
            if (path.Contains("/git/ref/heads/")) return Status(404);
            if (path.EndsWith("/git/refs")) return Status(201);
            if (path.EndsWith("/pulls"))
            {
                if (request.Method == HttpMethod.Get) return Json(Array.Empty<object>());
                var proposal = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
                Assert.Equal("LUP · README", proposal.GetProperty("title").GetString());
                return Json(new { number = 3 });
            }
            if (path.EndsWith("/pulls/3"))
                return Json(new { number = 3, state = source.Merged ? "closed" : "open", merged = source.Merged });
            if (!path.EndsWith("/contents/README.md")) return await ServeGitHub(request, ct);
            if (request.Method == HttpMethod.Put)
            {
                var body = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
                if (source.Deleted) Assert.False(body.TryGetProperty("sha", out _));
                else Assert.Equal(source.Sha, body.GetProperty("sha").GetString());
                Assert.Equal("LUP · README", body.GetProperty("message").GetString());
                var text = Encoding.UTF8.GetString(body.GetProperty("content").GetBytesFromBase64());
                if (body.GetProperty("branch").GetString() != "main")
                {
                    source.Proposal = text;
                    return Status(200);
                }
                source.Deleted = false;
                source.Text = text;
                source.Sha = new string('f', 40);
                if (source.LoseResponse) throw new HttpRequestException("Response lost after writing");
                return Status(200);
            }
            if (source.Deleted) return Status(404);
            return Json(new
            {
                type = "file", path = "README.md", encoding = "base64", sha = source.Sha,
                size = Encoding.UTF8.GetByteCount(source.Text), content = Convert.ToBase64String(Encoding.UTF8.GetBytes(source.Text))
            });
        });
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://fixture.invalid/") };
        source.Client = new GitHubClassroomClient(http, protection);
        return (id, new ProjectGitService(db, source.Client));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Teacher_readme_and_merged_proposal_do_not_award_even_on_retry_or_refresh(bool propose, bool loseResponse)
    {
        var source = new ReadmeSource { LoseResponse = loseResponse };
        var (id, git) = await ReadmeProjectAsync(source);
        await git.SyncReadmeAsync(id, null, null, default);
        var edit = new SaveProjectReadme(source.Sha, "main", ProjectWords(112), propose);
        var result = Read<ProjectReadme>(await As(teacher, clientOverride: source.Client).UpdateProjectReadme(id, edit, default));
        if (propose)
        {
            Assert.Equal("approval", result.Status);
            Assert.True(result.TeacherProposal);
            Assert.Equal("# Projekt", result.Text);
            Assert.Equal(edit.Text, source.Proposal);
            source.Merged = true;
            source.Sha = new string('b', 40);
            source.Text = source.Proposal! + "\n";
        }
        else Assert.Equal(loseResponse ? "error" : "synced", result.Status);

        var synced = Read<ProjectReadme>(await As(alice, clientOverride: source.Client).ProjectReadme(id, default));
        Assert.Equal("synced", synced.Status);
        Assert.True(synced.TeacherEdit);
        Assert.Equal("Underviser", synced.Author);
        var log = await db.ProjectGitInterventions.SingleAsync();
        Assert.Equal(teacher, log.TeacherSub);
        Assert.Equal(propose ? "proposal" : "readme", log.Action);
        Assert.NotNull(log.ConfirmedUtc);
        Assert.Equal(propose ? 3 : (int?)null, log.PullRequestNumber);
        Assert.True((await db.ProjectRepositories.SingleAsync()).ReadmeByTeacher);
        await Mercantec.Tech.Api.Learning.ProjectQuestAwards.ReadmeAsync(db, id, null, source.Sha, default);
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());
        Assert.Empty(await db.SubmissionRevisions.ToArrayAsync());

        source.Sha = new string('d', 40);
        source.Text = ProjectWords(124);
        Assert.False((await git.SyncReadmeAsync(id, null, null, default)).TeacherEdit);
        Assert.Equal(alice, (await db.QuestGoldAwards.SingleAsync()).UserSub);
    }

    [Fact]
    public async Task Teacher_can_restore_a_removed_readme_without_awarding_the_students()
    {
        var source = new ReadmeSource { Text = ProjectWords(115) };
        var (id, git) = await ReadmeProjectAsync(source, template: true);
        await git.SyncReadmeAsync(id, null, null, default);
        source.Deleted = true;
        var deleted = Read<ProjectReadme>(await As(teacher, clientOverride: source.Client).ProjectReadme(id, default));
        Assert.Equal("removed", deleted.Status);
        Assert.Null(deleted.Sha);
        Assert.Equal(source.Text, deleted.Text);
        var restored = Read<ProjectReadme>(await As(teacher, clientOverride: source.Client)
            .UpdateProjectReadme(id, new(null, "main", deleted.Text!), default));
        Assert.Equal("synced", restored.Status);
        Assert.True(restored.TeacherEdit);
        Assert.False(source.Deleted);
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());
    }

    [Fact]
    public async Task Only_a_teacher_of_this_active_project_can_intervene_without_group_membership()
    {
        var source = new ReadmeSource();
        var (id, _) = await ReadmeProjectAsync(source);
        var edit = new SaveProjectReadme(source.Sha, "main", "Lærernoter");
        var other = As(Guid.NewGuid(), clientOverride: source.Client);
        ((System.Security.Claims.ClaimsIdentity)other.User.Identity!).AddClaim(new("role", "Teacher"));
        Assert.IsType<NotFoundResult>(await other.UpdateProjectReadme(id, edit, default));
        Assert.IsType<NotFoundResult>(await other.ChooseProjectGit(id, new(null), default));
        await db.GroupProjects.ExecuteUpdateAsync(s => s.SetProperty(p => p.GitPaused, true));
        Assert.IsType<NotFoundResult>(await As(teacher, clientOverride: source.Client).UpdateProjectReadme(id, edit, default));
        Assert.Equal("# Projekt", source.Text);
        Assert.Empty(await db.ProjectGitInterventions.ToArrayAsync());
    }

    [Fact]
    public async Task Template_and_conflict_do_not_count_but_a_new_confirmed_GitHub_version_rewards_the_group_once()
    {
        var source = new ReadmeSource { Text = ProjectWords(140) };
        var (id, git) = await ReadmeProjectAsync(source, template: true);
        var starter = await git.SyncReadmeAsync(id, null, null, default);
        Assert.Equal("synced", starter.Status);
        Assert.Equal(source.Sha, (await db.ProjectRepositories.SingleAsync()).ReadmeBaselineSha);
        await git.SyncReadmeAsync(id, null, null, default);
        source.Sha = new string('b', 40);
        source.Text = ProjectWords(99) + "\n```\nord i kode\n```";
        await git.SyncReadmeAsync(id, null, null, default);
        source.Sha = new string('c', 40);
        source.Text = ProjectWords(110);
        var stale = new SaveProjectReadme(starter.Sha, "main", ProjectWords(120));
        Assert.Equal("conflict", (await git.SyncReadmeAsync(id, stale, alice, default)).Status);
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());

        source.Sha = new string('d', 40);
        source.Text = ProjectWords(100);
        await git.SyncReadmeAsync(id, null, null, default);
        await git.SyncReadmeAsync(id, null, null, default);
        var receipt = await db.SubmissionRevisions.SingleAsync();
        Assert.Equal(Guid.Empty, receipt.SubmittedBySub);
        Assert.Contains(source.Sha, receipt.Text);
        var award = await db.QuestGoldAwards.SingleAsync();
        Assert.Equal(alice, award.UserSub);
        Assert.Equal("readme", (await db.LearningQuests.SingleAsync(q => q.Id == award.QuestId)).ProjectRequirement);
        Assert.Equal(alice, (await db.AccountBadges.SingleAsync()).UserSub);
    }

    [Fact]
    public async Task Refresh_or_lowering_the_word_goal_cannot_redeem_old_text_but_a_new_LUP_edit_can()
    {
        var source = new ReadmeSource { Text = ProjectWords(50) };
        var (id, git) = await ReadmeProjectAsync(source);
        await git.SyncReadmeAsync(id, null, null, default);
        await db.LearningQuests.Where(q => q.ProjectRequirement == "readme")
            .ExecuteUpdateAsync(set => set.SetProperty(q => q.ProjectMinWords, 50));
        await git.SyncReadmeAsync(id, null, null, default);
        db.ProjectHoldSettings.Add(new() { HoldId = hold, TeacherSub = teacher, AutomationPaused = true });
        await db.SaveChangesAsync();
        source.Sha = new string('b', 40);
        source.Text = ProjectWords(51);
        await git.SyncReadmeAsync(id, null, null, default);
        await db.ProjectHoldSettings.ExecuteUpdateAsync(set => set.SetProperty(h => h.AutomationPaused, false));
        await git.SyncReadmeAsync(id, null, null, default);
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());

        var edit = new SaveProjectReadme(source.Sha, "main", ProjectWords(52));
        Assert.Equal("synced", (await git.SyncReadmeAsync(id, edit, alice, default)).Status);
        await git.SyncReadmeAsync(id, edit, alice, default);
        Assert.Equal(alice, (await db.SubmissionRevisions.SingleAsync()).SubmittedBySub);
        Assert.Equal(alice, (await db.QuestGoldAwards.SingleAsync()).UserSub);
    }

    [Fact]
    public async Task Open_pull_request_is_not_proof_until_the_new_content_is_merged_into_the_default_branch()
    {
        var source = new ReadmeSource();
        var (id, git) = await ReadmeProjectAsync(source);
        await git.SyncReadmeAsync(id, null, null, default);
        (await db.ProjectRepositories.SingleAsync()).PullRequestNumber = 3;
        await db.SaveChangesAsync();
        Assert.Equal("approval", (await git.SyncReadmeAsync(id, null, null, default)).Status);
        Assert.Empty(await db.QuestGoldAwards.ToArrayAsync());
        source.Merged = true;
        source.Text = ProjectWords(100);
        source.Sha = new string('c', 40);
        Assert.Equal("synced", (await git.SyncReadmeAsync(id, null, null, default)).Status);
        Assert.Equal(alice, (await db.QuestGoldAwards.SingleAsync()).UserSub);
    }
}
