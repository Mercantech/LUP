using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mercantec.Tech.Api.Integrations.GitHub;
using Microsoft.AspNetCore.DataProtection;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GitHubClassroomClientTests
{
    private const string Token = "github_pat_TESTONLY";
    private readonly Guid teacher = Guid.NewGuid();
    private readonly Guid workspace = Guid.NewGuid();

    [Fact]
    public async Task Token_must_belong_to_an_active_member_and_cannot_be_reused_by_another_LUP_user()
    {
        var github = new GitHub();
        var client = github.Client();
        var org = await Bind(client);
        Assert.DoesNotContain(Token, org.ProtectedToken);
        Assert.DoesNotContain(org.ProtectedToken, JsonSerializer.Serialize(org));
        Assert.DoesNotContain(Token, org.ToString());
        var wrongGitHub = await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            client.BindOrganizationAsync("school", Token, 999, teacher, default));
        Assert.Equal(403, wrongGitHub.StatusCode);
        var copied = await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            client.ListTemplatesAsync(org with { TeacherSub = Guid.NewGuid() }, default));
        Assert.Equal(409, copied.StatusCode);
        github.Role = "member";
        Assert.Equal(13, (await Bind(client)).OrganizationId);
        github.State = "pending";
        var demoted = await Assert.ThrowsAsync<ClassroomGitHubException>(() => client.ListTemplatesAsync(org, default));
        Assert.Equal(403, demoted.StatusCode);
    }

    [Fact]
    public async Task Template_creation_retries_only_its_own_workspace_and_invites_the_current_verified_login()
    {
        var github = new GitHub();
        var client = github.Client();
        var org = await Bind(client);
        string? description = null;
        int creates = 0;
        bool invited = false;
        github.Handle = (method, path, body, bearer) =>
        {
            switch ((method, path))
            {
                case ("GET", "/repos/school/quest-a"):
                    return description is null ? Status(404) : Json(Repo(description));
                case ("GET", "/repos/open/template"):
                    Assert.Equal(Token, bearer);
                    return Json(new { id = 6, name = "template", full_name = "open/template", owner = new { id = 21, login = "open" }, is_template = true, @private = false });
                case ("POST", "/repos/open/template/generate"):
                    creates++;
                    Assert.Equal(Token, bearer);
                    Assert.True(body.GetProperty("private").GetBoolean());
                    description = body.GetProperty("description").GetString();
                    return Json(Repo(description));
                case ("GET", "/repositories/25"):
                    return Json(Repo(description));
                case ("GET", "/user/7"):
                    return Json(new { id = 7, login = "renamed" });
                case ("PUT", "/repos/school/quest-a/collaborators/renamed"):
                    invited = true;
                    Assert.Equal("push", body.GetProperty("permission").GetString());
                    return Status(204);
                default: throw new InvalidOperationException(path);
            }
        };
        var created = await client.ProvisionRepositoryAsync(org, "quest-a", "open/template", true, workspace, null, default);
        Assert.Equal("https://github.com/school/quest-a", created.HtmlUrl);
        var recovered = await client.ProvisionRepositoryAsync(org, "quest-a", "open/template", true, workspace, null, default);
        Assert.Equal(created, recovered);
        Assert.Equal(1, creates);
        var collision = await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            client.ProvisionRepositoryAsync(org, "quest-a", "open/template", true, Guid.NewGuid(), null, default));
        Assert.Equal(409, collision.StatusCode);
        await client.AddCollaboratorAsync(org, created.Id, 7, default);
        Assert.True(invited);
        Assert.Equal(created, await client.ProvisionRepositoryAsync(org, "old-name", null, true, workspace, created.Id, default));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task Private_template_from_another_org_requires_source_administration_and_private_destination(
        bool isAdmin, bool destinationPrivate, bool allowed)
    {
        var github = new GitHub();
        var client = github.Client();
        var org = await Bind(client);
        github.Handle = (_, path, _, bearer) =>
        {
            Assert.Equal("/repos/other/private-template", path);
            Assert.Equal(Token, bearer);
            return Json(new { id = 100, name = "private-template", full_name = "other/private-template",
                owner = new { id = 101, login = "other" }, is_template = true, @private = true, permissions = new { admin = isAdmin } });
        };
        var action = () => client.ValidateTemplateAsync(org, "other/private-template", default, isPrivate: destinationPrivate);
        if (allowed) await action();
        else await Assert.ThrowsAsync<ClassroomGitHubException>(action);
    }

    [Fact]
    public async Task Creates_empty_repo_and_team_and_binds_write_access_to_the_group()
    {
        var github = new GitHub();
        var client = github.Client();
        var org = await Bind(client);
        var writes = new List<string>();
        string? teamDescription = null;
        github.Handle = (method, path, body, _) =>
        {
            switch ((method, path))
            {
                case ("GET", "/repos/school/quest-a"): return Status(404);
                case ("POST", "/orgs/school/repos"):
                    Assert.False(body.GetProperty("auto_init").GetBoolean());
                    return Json(Repo(body.GetProperty("description").GetString()));
                case ("GET", "/orgs/school/teams/quest-a"):
                    return teamDescription is null ? Status(404) : Json(new { id = 51, slug = "quest-a", description = teamDescription });
                case ("POST", "/orgs/school/teams"):
                    teamDescription = body.GetProperty("description").GetString();
                    return Json(new { id = 51, slug = "quest-a", description = teamDescription });
                case ("GET", "/organizations/13/team/51"): return Json(new { id = 51, slug = "quest-a" });
                case ("GET", "/repositories/25"): return Json(Repo(null));
                case ("GET", "/user/7"): return Json(new { id = 7, login = "student" });
                case ("PUT", "/organizations/13/team/51/repos/school/quest-a"):
                    writes.Add(body.GetProperty("permission").GetString()!);
                    return Status(204);
                case ("PUT", "/organizations/13/team/51/memberships/student"):
                    writes.Add(body.GetProperty("role").GetString()!);
                    return Status(200);
                default: throw new InvalidOperationException(path);
            }
        };
        var repo = await client.ProvisionRepositoryAsync(org, "quest-a", null, true, workspace, null, default);
        var teamId = await client.EnsureTeamAsync(org, "quest-a", workspace, default);
        Assert.Equal(teamId, await client.EnsureTeamAsync(org, "quest-a", workspace, default));
        await client.GrantTeamAccessAsync(org, teamId, repo.Id, 7, false, default);
        Assert.Equal(["push", "member"], writes);
    }

    [Fact]
    public async Task Activity_counts_verified_GitHub_ids_and_skips_the_generated_root_commit()
    {
        var github = new GitHub();
        var client = github.Client();
        var org = await Bind(client);
        var start = new DateTimeOffset(2026, 2, 1, 10, 0, 0, TimeSpan.Zero);
        object Commit(string message, int hours, string[] parents) => new
        {
            author = new { id = 7, login = "student" },
            commit = new { message, committer = new { date = start.AddHours(hours) } }, parents
        };
        github.Handle = (_, path, _, _) => path switch
        {
            "/repositories/25" => Json(Repo(null)),
            "/repos/school/quest-a/commits" => Json(new[] { Commit("Aflever opgave\nDetaljer", 3, ["parent"]), Commit("Initial commit", 0, []) }),
            _ => throw new InvalidOperationException(path)
        };
        var activity = await client.GetActivityAsync(org, 25, start, default);
        Assert.Equal(1, activity.CommitCount);
        Assert.Equal(1, activity.CommitsByAuthor[7]);
        Assert.Equal(start.AddHours(3), activity.LastCommitByAuthor![7]);
        Assert.Equal("Aflever opgave", activity.LastCommitMessage);
        Assert.Equal("student", activity.LastCommitAuthor);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cv_summary_uses_only_descriptive_commits_by_the_verified_author(bool withOwnWork)
    {
        var github = new GitHub();
        var client = github.Client();
        var org = await Bind(client);
        var start = DateTimeOffset.Parse("2026-02-01T10:00:00Z");
        object Commit(int id, string message, params string[] parents) => new
        {
            author = new { id }, commit = new { message, committer = new { date = start } }, parents
        };
        var commits = new List<object> { Commit(8, "Teammate feature", "p"), Commit(7, "Initial commit"),
            Commit(7, "Merge student branch", "p", "q"), Commit(7, "Update files", "p") };
        if (withOwnWork)
        {
            commits.Add(Commit(7, "feat: Søgning i kataloget\nPrivate detaljer", "p"));
            commits.Add(Commit(7, "Søgning i kataloget", "p"));
            commits.Add(Commit(7, "test: Test af søgeresultater", "p"));
        }
        github.Handle = (_, path, _, _) => path switch
        {
            "/repositories/25" => Json(Repo(null)),
            "/user/7" => Json(new { id = 7, login = "student" }),
            "/repos/school/quest-a/commits" => Json(commits),
            _ => throw new InvalidOperationException(path)
        };
        var result = await client.GetCvContributionAsync(org, 25, 7, start, default);
        if (withOwnWork) Assert.Equal("Jeg arbejdede med nye funktioner og test. Mine ændringer omfattede »Søgning i kataloget« og »Test af søgeresultater«.", result);
        else Assert.Null(result);
    }

    private Task<ClassroomGitHubOrganization> Bind(GitHubClassroomClient client) =>
        client.BindOrganizationAsync("school", Token, 9, teacher, default);

    private static object Repo(string? description, bool isPrivate = true) => new
    {
        id = 25, name = "quest-a", full_name = "school/quest-a", owner = new { id = 13, login = "school" },
        @private = isPrivate, description, created_at = "2026-02-01T10:00:00Z"
    };
    private static HttpResponseMessage Json(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
    private static HttpResponseMessage Status(int status) => new((HttpStatusCode)status);

    private sealed class GitHub : HttpMessageHandler
    {
        public string Role { get; set; } = "admin";
        public string State { get; set; } = "active";
        public Func<string, string, JsonElement, string?, HttpResponseMessage> Handle { get; set; } =
            (_, path, _, _) => throw new InvalidOperationException(path);
        public GitHubClassroomClient Client() => new(new HttpClient(this) { BaseAddress = new Uri("https://api.github.com/") },
            new EphemeralDataProtectionProvider());
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            var bearer = request.Headers.Authorization?.Parameter;
            if (path == "/user/memberships/orgs/school")
            {
                Assert.Equal(Token, bearer);
                return Json(new { state = State, role = Role, user = new { id = 9, login = "teacher" }, organization = new { id = 13, login = "school" } });
            }
            var body = request.Content == null ? default : await request.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            return Handle(request.Method.Method, path, body, bearer);
        }
    }
}
