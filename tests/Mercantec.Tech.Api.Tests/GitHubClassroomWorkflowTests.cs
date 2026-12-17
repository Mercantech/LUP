using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GitHubClassroomWorkflowTests : IAsyncLifetime
{
    private readonly Guid hold = Guid.NewGuid(), quest = Guid.NewGuid(), teacher = Guid.NewGuid(), alice = Guid.NewGuid(), bob = Guid.NewGuid();
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly Dictionary<Guid, long> linked = [];
    private readonly Dictionary<long, string> createdRepos = [];
    private readonly Dictionary<long, bool> repoPrivacy = [];
    private readonly List<string> grants = [];
    private readonly EphemeralDataProtectionProvider protection = new();
    private AppDbContext db = null!;
    private Guid binding;
    private int createCalls;
    private Action? afterRepo;
    private Func<Task>? onFileRead;
    private string? teamMembership = "active";
    private readonly Dictionary<long, string> teams = [];
    private readonly List<(long Team, string Login, string Action)> teamChanges = [];

    public async Task InitializeAsync()
    {
        await connection.OpenAsync();
        db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        db.Hold.Add(new Hold { Id = hold, Name = "H3", Forloeb = new Forloeb { Id = Guid.NewGuid(), CreatedBySub = teacher } });
        db.LearningQuests.Add(new() { Id = quest, HoldId = hold, Title = "C#", Published = true });
        linked[alice] = 7; linked[bob] = 8; linked[teacher] = 9;
        foreach (var (sub, id) in linked)
        {
            db.GitHubAccountProfiles.Add(new() { UserSub = sub, GitHubId = id, AuthLogin = $"user-{id}" });
            if (sub != teacher) db.Memberships.Add(new() { Id = Guid.NewGuid(), HoldId = hold, UserSub = sub, DisplayName = $"Elev {id}" });
        }
        await db.SaveChangesAsync();
        binding = Read<GitHubClassroomOrganization>(await As(teacher).Bind(hold, new("Mercantec-GHC", 9, "demoToken"), default)).Id;
    }

    public async Task DisposeAsync() { await db.DisposeAsync(); await connection.DisposeAsync(); }

    [Fact]
    public async Task Student_retries_same_repo_only_after_fresh_Auth_confirmation_and_keeps_existing_draft()
    {
        var a = Read<GitHubClassroomAssignment>(await As(teacher).Save(quest, new(binding, null, Slug: "coding"), default));
        Assert.Equal("coding", Read<GitHubClassroomAssignment>(await As(alice).Invite(a.InviteToken!, default)).Slug);
        db.QuestSubmissions.Add(new() { Id = Guid.NewGuid(), QuestId = quest, OwnerKey = $"u:{alice:N}", CreatedBySub = alice, DraftText = "Mit udkast" });
        await db.SaveChangesAsync();
        afterRepo = () => linked.Remove(alice);
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(() => As(alice).Accept(quest, new(7), default))).StatusCode);
        Assert.Empty(grants);
        var failed = await db.ClassroomEnrollments.AsNoTracking().SingleAsync();
        Assert.Equal("failed", failed.Status);
        Assert.Equal(1, createCalls);

        linked[alice] = 7;
        Assert.IsType<NoContentResult>(await As(teacher).Reopen(quest, failed.Id, default));
        Assert.Empty(grants);
        var ready = Read<GitHubClassroomAssignment>(await As(alice).Accept(quest, new(7), default));
        Assert.Equal("active", ready.Enrollment!.Status);
        Assert.True(ready.IsPrivate);
        Assert.True(Assert.Single(repoPrivacy).Value);
        Assert.Single(grants);
        Assert.Equal(1, createCalls);
        Assert.Equal("Mit udkast", (await db.QuestSubmissions.AsNoTracking().SingleAsync()).DraftText);
        Assert.Single(Read<GitHubClassroomAssignment[]>(await As(alice).Mine(default)));
        Assert.Empty(Read<GitHubClassroomAssignment[]>(await As(bob).Mine(default)));
        var space = await db.ClassroomWorkspaces.AsNoTracking().SingleAsync();
        Assert.Null(Read<CvContributionSuggestion>(await As(alice).CvContribution(space.Id, default)).Text);
        linked.Remove(alice);
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(() => As(alice).CvContribution(space.Id, default))).StatusCode);
        linked[alice] = 7;
        Assert.IsType<NotFoundResult>(await As(bob).CvContribution(space.Id, default));
        Assert.IsType<NotFoundResult>(await As(bob).Repository(space.Id, default));
        Assert.NotNull(Read<GitHubClassroomRepositoryLink>(await As(alice).Repository(space.Id, default)).Url);
        Assert.Single(Read<GitHubClassroomDashboard>(await As(teacher).Dashboard(quest, default)).Repositories);
        Assert.IsType<NotFoundResult>(await As(alice).Dashboard(quest, default));
        await As(alice).Accept(quest, new(7), default);
        Assert.Single(grants);
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(() => As(alice).Accept(quest, new(8), default))).StatusCode);
    }

    [Fact]
    public async Task Student_created_team_reuses_LUP_group_draft_and_repo_and_membership_controls_current_reads()
    {
        await db.LearningQuests.ExecuteUpdateAsync(u => u.SetProperty(q => q.SubmissionMode, "group"));
        await As(teacher).Save(quest, new(binding, null, Slug: "class", MaxTeamSize: 1, AllowStudentGroups: true), default);
        var first = Read<GitHubClassroomAssignment>(await As(alice).CreateGroup(quest, new("Blå", 7), default));
        var gid = first.Enrollment!.GroupId!.Value;
        Assert.False(first.IsPrivate);
        Assert.False(Assert.Single(repoPrivacy).Value);
        Assert.True((await db.ProjectRepositories.SingleAsync()).IsPublic);
        Assert.False((await db.ClassroomWorkspaces.SingleAsync()).IsPrivate);
        var listedGroup = Assert.Single(Read<GitHubClassroomGroup[]>(await As(bob).Groups(quest, default)));
        var listedMember = Assert.Single(listedGroup.Members);
        Assert.Equal("Elev 7", listedMember.DisplayName);
        Assert.Equal(7, listedMember.GitHubId);
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(() => As(bob).JoinGroup(quest, gid, new(8), default))).StatusCode);
        await As(teacher).Save(quest, new(binding, null, Slug: "class", MaxTeamSize: 2, AllowStudentGroups: true), default);
        var second = Read<GitHubClassroomAssignment>(await As(bob).JoinGroup(quest, gid, new(8), default));
        Assert.Equal(first.Enrollment.SubmissionId, second.Enrollment!.SubmissionId);
        Assert.Equal(first.Enrollment.RepositoryUrl, second.Enrollment.RepositoryUrl);
        Assert.Equal(["member", "member"], grants);
        Assert.Equal(1, createCalls);
        var w = await db.ClassroomWorkspaces.AsNoTracking().SingleAsync();
        var draft = await db.QuestSubmissions.AsNoTracking().SingleAsync();
        Assert.Equal($"/github/repo/{w.Id:D}", draft.DraftText);
        Assert.Equal("draft", draft.State);
        Assert.NotNull((await db.LearningGroups.AsNoTracking().SingleAsync()).GroupSetId);

        await db.LearningGroupMembers.Where(m => m.Membership.UserSub == alice).ExecuteDeleteAsync();
        Assert.Empty(Read<GitHubClassroomAssignment[]>(await As(alice).Mine(default)));
        Assert.IsType<NotFoundResult>(await As(alice).CvContribution(w.Id, default));
        Assert.IsType<NotFoundResult>(await As(alice).Repository(w.Id, default));
        Assert.Null(Read<GitHubClassroomAssignment>(await As(alice).Get(quest, default)).Enrollment);
        Assert.Null(Read<GitHubClassroomAssignment[]>(await As(alice).Hold(hold, default)).Single().Enrollment);
        Assert.Equal(403, (await Assert.ThrowsAsync<ClassroomGitHubException>(() => As(alice).Accept(quest, new(7, gid), default))).StatusCode);
        Assert.Equal(2, grants.Count);
    }

    [Fact]
    public async Task Hold_and_roster_are_checked_before_any_GitHub_mutation()
    {
        var roster = Guid.NewGuid();
        db.ClassroomRosters.Add(new() { Id = roster, HoldId = hold, Name = "Valgte", MemberCount = 1,
            MembersJson = """[{"email":"other@example.org"}]""" });
        await db.SaveChangesAsync();
        await As(teacher).Save(quest, new(binding, null, RosterId: roster), default);
        Assert.Equal(403, (await Assert.ThrowsAsync<ClassroomGitHubException>(() => As(alice).Accept(quest, new(7), default))).StatusCode);
        Assert.Equal(0, createCalls);
        Assert.Empty(await db.ClassroomEnrollments.ToListAsync());
        await As(teacher).Save(quest, new(binding, null, RosterId: roster, EnforceRoster: false), default);
        await db.Memberships.Where(m => m.UserSub == alice).ExecuteDeleteAsync();
        Assert.IsType<NotFoundResult>(await As(alice).Accept(quest, new(7), default));
        Assert.Equal(0, createCalls);
    }

    [Fact]
    public async Task Teacher_overview_counts_only_managed_holds_and_forbids_students()
    {
        var otherHold = new Hold { Id = Guid.NewGuid(), Name = "Andet hold", Forloeb = new Forloeb { Id = Guid.NewGuid(), CreatedBySub = Guid.NewGuid() } };
        db.Hold.Add(otherHold);
        db.ClassroomBindings.Add(new() { Id = Guid.NewGuid(), HoldId = otherHold.Id, TeacherSub = otherHold.Forloeb.CreatedBySub, Login = "andet" });
        await db.SaveChangesAsync();
        await As(teacher).Save(quest, new(binding, null), default);
        await As(alice).Accept(quest, new(7), default);
        Assert.Equal(new ClassroomHoldSummary(hold, "H3", 1, 1, 1, 0),
            Assert.Single(Read<ClassroomHoldSummary[]>(await As(teacher).TeacherHolds(default))));
        Assert.IsType<ForbidResult>(await As(alice).TeacherHolds(default));
        var renamed = Read<GitHubClassroomOrganization>(await As(teacher).RenameOrganization(hold, binding, new("Robotværkstedet"), default));
        Assert.Equal("Robotværkstedet", renamed.DisplayName);
        Assert.Equal("Mercantec-GHC", renamed.Login);
        Assert.IsType<NotFoundResult>(await As(alice).RenameOrganization(hold, binding, new("Andet"), default));
    }

    private GitHubClassroomController As(Guid sub, Microsoft.Extensions.Configuration.IConfiguration? configuration = null,
        GitHubClassroomClient? clientOverride = null)
    {
        db.ChangeTracker.Clear();
        var http = new DefaultHttpContext();
        var claims = new List<Claim> { new("sub", sub.ToString()), new("email", "student@example.org") };
        if (sub == teacher) claims.Add(new("role", "Teacher"));
        http.User = new(new ClaimsIdentity(claims, "test"));
        http.Request.Headers.Authorization = $"Bearer test-{sub:N}";
        var sources = new GitHubProfileSources(new FakeClients((name, request) =>
        {
            if (name == GitHubProfileSources.PublicClient)
            {
                var uid = long.Parse(request.RequestUri!.Segments.Last());
                return Json(new { id = uid, login = $"user-{uid}" });
            }
            Assert.Equal($"Bearer test-{sub:N}", request.Headers.Authorization?.ToString());
            var accounts = linked.TryGetValue(sub, out var id) ? new[] { new { id = id.ToString(), login = $"user-{id}", linkedAtUtc = DateTimeOffset.UtcNow } } : [];
            return Json(new { sub, accounts });
        }));
        var client = new HttpClient(new Handler(ServeGitHub)) { BaseAddress = new Uri("https://api.github.com/") };
        return new(db, new CourseAccess(db), sources, clientOverride ?? new GitHubClassroomClient(client, protection, configuration)) { ControllerContext = new() { HttpContext = http } };
    }

    private async Task<HttpResponseMessage> ServeGitHub(HttpRequestMessage request, CancellationToken ct)
    {
        var path = request.RequestUri!.AbsolutePath;
        var body = request.Content is null ? default : await request.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (path == "/user/memberships/orgs/Mercantec-GHC") return Json(new { user = new { id = 9 }, role = "admin", state = "active", organization = new { id = 147827278, login = "Mercantec-GHC" } });
        if (request.Method == HttpMethod.Post && path is "/orgs/Mercantec-GHC/repos" or "/repos/Mercantec-GHC/starter/generate")
        {
            if (path.EndsWith("/generate"))
            {
                Assert.Equal(ProjectGitDefaults.Organization, body.GetProperty("owner").GetString());
                Assert.False(body.GetProperty("private").GetBoolean());
                generatedCopies++;
            }
            createCalls++;
            var name = body.GetProperty("name").GetString()!;
            var repositoryId = 24L + createCalls;
            createdRepos[repositoryId] = name;
            repoPrivacy[repositoryId] = body.GetProperty("private").GetBoolean();
            afterRepo?.Invoke(); afterRepo = null;
            return Json(Repo(repositoryId, name, body.GetProperty("description").GetString()));
        }
        if (path.StartsWith("/repositories/"))
        {
            var id = long.Parse(path.Split('/').Last());
            return Json(Repo(id, createdRepos[id], null));
        }
        if (path == "/repos/Mercantec-GHC/starter")
            return Json(new { id = 100, is_template = true, full_name = "Mercantec-GHC/starter", owner = new { id = 147827278 }, @private = false, visibility = "public" });
        if (path == "/repos/Mercantec-GHC/starter/contents") return Json(new[] { new { name = "README.md", type = "file" } });
        if (path.EndsWith("/contents/src")) return Json(new[] { new { name = "Code.cs", path = "src/Code.cs", type = "file", size = 2 } });
        if (path.EndsWith("/contents/src/Code.cs"))
        {
            if (onFileRead != null) await onFileRead();
            return Json(new { type = "file", path = "src/Code.cs", size = 2, encoding = "base64", content = "T0s=" });
        }
        if (path.StartsWith("/user/"))
        {
            var id = long.Parse(path.Split('/').Last());
            return Json(new { id, login = $"student-{id}" });
        }
        if (path.Contains("/collaborators/")) { grants.Add("push"); return Status(204); }
        if (path.EndsWith("/commits")) return Json(Array.Empty<object>());
        if (path.StartsWith("/repos/Mercantec-GHC/") && request.Method == HttpMethod.Get) return Status(404);
        if (path.StartsWith("/orgs/Mercantec-GHC/teams/")) return Status(404);
        if (path == "/orgs/Mercantec-GHC/teams")
        {
            var id = 51L + teams.Count;
            teams[id] = body.GetProperty("name").GetString()!;
            return Json(new { id, slug = teams[id], description = body.GetProperty("description").GetString() });
        }
        if (path.StartsWith("/organizations/147827278/team/"))
        {
            var parts = path.Split('/');
            var id = long.Parse(parts[4]);
            if (parts.Length == 5) return Json(new { id, slug = teams[id] });
            if (parts[5] == "repos") return Status(204);
            if (parts[5] == "memberships")
            {
                if (request.Method == HttpMethod.Get) return teamMembership == null ? Status(404) : Json(new { state = teamMembership });
                var action = request.Method == HttpMethod.Delete ? "revoke" : body.GetProperty("role").GetString()!;
                teamChanges.Add((id, parts[6], action));
                grants.Add(action);
                return Status(200);
            }
        }
        throw new InvalidOperationException(path);
    }

    private object Repo(long id, string name, string? description) => new
        { id, name, full_name = $"Mercantec-GHC/{name}", owner = new { id = 147827278, login = "Mercantec-GHC" }, description,
            @private = repoPrivacy[id], visibility = repoPrivacy[id] ? "private" : "public", default_branch = "main", created_at = DateTimeOffset.UtcNow };
    private static T Read<T>(IActionResult action) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(action).Value);
    private static HttpResponseMessage Json(object data) => new(HttpStatusCode.OK) { Content = JsonContent.Create(data) };
    private static HttpResponseMessage Status(int status) => new((HttpStatusCode)status);
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) => send(r, ct);
    }
    private sealed class FakeClients(Func<string, HttpRequestMessage, HttpResponseMessage> send) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new Handler((r, _) => Task.FromResult(send(name, r)))) { BaseAddress = new Uri("https://fixture.invalid") };
    }
}
