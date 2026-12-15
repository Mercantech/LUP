using System.Text;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GitHubClassroomClientTests
{
    private static object ReadmeRepo(bool isPrivate = true) => new
    {
        id = 25, name = "quest-a", full_name = "school/quest-a", owner = new { id = 13, login = "school" }, default_branch = "trunk", @private = isPrivate
    };

    private static object ReadmeFile(string text, string sha) => new
    {
        type = "file", path = "README.md", encoding = "base64", size = text.Length, sha,
        content = Convert.ToBase64String(Encoding.UTF8.GetBytes(text))
    };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Readme_uses_branch_and_sha_detects_competing_edits_and_retries_without_an_extra_commit(bool isPrivate)
    {
        var github = new GitHub();
        var client = github.Client();
        var org = await Bind(client);
        var text = "Skabelon";
        var sha = new string('a', 40);
        var commits = 0;
        github.Handle = (method, path, body, _) =>
        {
            if (path == "/repositories/25") return Json(ReadmeRepo(isPrivate));
            if (path.EndsWith("/commits")) return Json(Array.Empty<object>());
            if (path.EndsWith("/contents/README.md"))
            {
                if (method == "GET") return Json(ReadmeFile(text, sha));
                Assert.Equal("trunk", body.GetProperty("branch").GetString());
                Assert.Equal(sha, body.GetProperty("sha").GetString());
                Assert.Equal(isPrivate ? "LUP · README · Maja" : "LUP · README", body.GetProperty("message").GetString());
                text = Encoding.UTF8.GetString(body.GetProperty("content").GetBytesFromBase64());
                sha = new string('c', 40);
                commits++;
                throw new HttpRequestException("Response lost after GitHub committed");
            }
            throw new InvalidOperationException(path);
        };
        var first = await client.ReadmeAsync(org, 25, "", null, null, default);
        Assert.Equal("Skabelon", first.Text);
        var edit = new SaveProjectReadme(first.Sha, first.Branch!, "Majas ændringer");
        sha = new string('b', 40);
        text = "Alis ændringer";
        var conflict = await client.ReadmeAsync(org, 25, "Maja", edit, null, default);
        Assert.Equal("conflict", conflict.Status);
        Assert.Equal("Alis ændringer", conflict.Text);
        Assert.Equal(0, commits);
        edit = edit with { Sha = conflict.Sha, Text = conflict.Text + "\n" + edit.Text };
        await Assert.ThrowsAsync<ClassroomGitHubException>(() => client.ReadmeAsync(org, 25, "Maja", edit, null, default));
        var retry = await client.ReadmeAsync(org, 25, "Maja", edit, null, default);
        Assert.Equal("synced", retry.Status);
        Assert.Equal(edit.Text, retry.Text);
        Assert.Equal(1, commits);
    }

    [Fact]
    public async Task Missing_readme_is_explicit_and_protected_branch_stays_pending_until_merged()
    {
        var github = new GitHub();
        var client = github.Client();
        var org = await Bind(client);
        var empty = true;
        var merged = false;
        var closed = false;
        int writes = 0;
        var sha = new string('b', 40);
        github.Handle = (method, path, body, _) =>
        {
            if (path == "/repositories/25") return Json(ReadmeRepo(false));
            if (path.EndsWith("/commits")) return Json(Array.Empty<object>());
            if (path.EndsWith("/commits/trunk")) return Json(new { sha });
            if (path.Contains("/git/ref/heads")) return Status(404);
            if (path.EndsWith("/git/refs")) return Status(201);
            if (path.EndsWith("/contents/README.md"))
            {
                if (method == "GET") return empty ? Status(404) : Json(ReadmeFile(merged ? "ny" : "før", sha));
                Assert.Equal("LUP · README", body.GetProperty("message").GetString());
                if (body.GetProperty("branch").GetString() == "trunk") return Status(403);
                writes++;
                return Status(200);
            }
            if (path.EndsWith("/pulls"))
            {
                if (method != "POST") return Json(Array.Empty<object>());
                Assert.Equal("LUP · README", body.GetProperty("title").GetString());
                Assert.DoesNotContain("Ali", body.ToString());
                return Json(new { number = 4 });
            }
            if (path.EndsWith("/pulls/4")) return Json(new { number = 4, state = closed ? "closed" : "open", merged });
            throw new InvalidOperationException(path);
        };
        Assert.Equal("missing", (await client.ReadmeAsync(org, 25, "", null, null, default)).Status);
        empty = false;
        var edit = new SaveProjectReadme(sha, "trunk", "ny");
        Assert.Equal("blocked", (await client.ReadmeAsync(org, 25, "Ali", edit, null, default)).Status);
        var proposal = await client.ReadmeAsync(org, 25, "Ali", edit with { PullRequest = true }, null, default);
        Assert.Equal("approval", proposal.Status);
        Assert.EndsWith("/pull/4", proposal.PullRequestUrl);
        Assert.Equal("før", proposal.Text);
        Assert.Equal("approval", (await client.ReadmeAsync(org, 25, "", null, 4, default)).Status);
        closed = true;
        Assert.Equal("declined", (await client.ReadmeAsync(org, 25, "", null, 4, default)).Status);
        merged = true;
        Assert.Equal("synced", (await client.ReadmeAsync(org, 25, "", null, 4, default)).Status);
        Assert.Equal(1, writes);
    }

    [Fact]
    public async Task Old_private_template_form_cannot_publish_after_an_upgrade()
    {
        var client = new GitHub().Client();
        var org = await Bind(client);
        var error = await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            client.CreateTemplateAsync(org, new("starter", null, "# Skabelon", []), default));
        Assert.Equal(409, error.StatusCode);
    }

    [Theory]
    [InlineData(true, "private")]
    [InlineData(true, "internal")]
    [InlineData(false, "internal")]
    public async Task Public_project_never_copies_a_private_or_internal_template(bool isPrivate, string visibility)
    {
        var github = new GitHub();
        var client = github.Client();
        var org = await Bind(client);
        var template = new { id = 6, full_name = "school/hidden", owner = new { id = 13, login = "school" },
            is_template = true, @private = isPrivate, visibility };
        github.Handle = (method, path, _, _) =>
        {
            Assert.Equal("GET", method);
            return path switch
            {
                "/orgs/school/repos" => Json(new object[] { template, new { id = 7, full_name = "school/open",
                    owner = new { id = 13, login = "school" }, is_template = true, @private = false, visibility = "public" } }),
                "/repos/school/hidden" => Json(template),
                "/repos/school/new" => Status(404),
                _ => throw new InvalidOperationException(path)
            };
        };
        Assert.Equal("school/open", Assert.Single(await client.ListTemplatesAsync(org, default, publicOnly: true)));
        Assert.Equal(2, (await client.ListTemplatesAsync(org, default)).Count);
        await Assert.ThrowsAsync<ClassroomGitHubException>(() => client.DescribeTemplateAsync(org, "school/hidden", default));
        await Assert.ThrowsAsync<ClassroomGitHubException>(() => client.ProvisionRepositoryAsync(
            org, "new", "school/hidden", false, Guid.NewGuid(), null, default));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Organization_must_allow_public_creation_regardless_of_private_permissions(bool allowed)
    {
        var github = new GitHub { Role = "member" };
        var client = github.Client();
        var org = await Bind(client);
        github.Handle = (_, path, _, _) => path == "/orgs/school"
            ? Json(new { id = 13, members_can_create_public_repositories = allowed,
                members_can_create_private_repositories = !allowed, members_can_create_repositories = true })
            : throw new InvalidOperationException(path);
        if (allowed) await client.ValidateDestinationAsync(org, default);
        else Assert.Equal(403, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            client.ValidateDestinationAsync(org, default))).StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Readme_draft_is_never_sent_if_visibility_changed(bool wasPublic)
    {
        var github = new GitHub();
        var client = github.Client();
        var org = await Bind(client);
        github.Handle = (method, path, _, _) => method == "GET" && path == "/repositories/25"
            ? Json(ReadmeRepo(isPrivate: wasPublic)) : throw new InvalidOperationException(path);
        var error = await Assert.ThrowsAsync<ClassroomGitHubException>(() => client.ReadmeAsync(
            org, 25, "Elev", new(null, "trunk", "Kladde"), null, default, wasPublic));
        Assert.Equal(409, error.StatusCode);
    }

    [Fact]
    public async Task Public_template_is_marked_as_a_template_after_the_readme_and_start_files()
    {
        var github = new GitHub();
        var client = github.Client();
        var org = await Bind(client);
        var uploads = new Dictionary<string, string>();
        var published = false;
        string? description = null;
        github.Handle = (method, path, body, _) =>
        {
            if (path == "/orgs/school/repos")
            {
                Assert.False(body.GetProperty("private").GetBoolean());
                Assert.False(body.GetProperty("auto_init").GetBoolean());
                description = body.GetProperty("description").GetString();
                return Json(Repo(description, isPrivate: false));
            }
            if (path == "/repos/school/quest-a")
            {
                if (method == "PATCH")
                {
                    Assert.Equal(2, uploads.Count);
                    published = body.GetProperty("is_template").GetBoolean();
                    description = body.GetProperty("description").GetString();
                    return Status(200);
                }
                if (!published) return Status(404);
                return Json(new { id = 25, is_template = true, full_name = "school/quest-a", description,
                    owner = new { id = 13, login = "school" }, @private = false });
            }
            if (path.EndsWith("/contents")) return Json(new[] { new { name = "README.md", type = "file" } });
            if (path.Contains("/contents/"))
            {
                if (method == "GET") return Status(404);
                Assert.False(published);
                uploads[path.Split("/contents/")[1]] = Encoding.UTF8.GetString(body.GetProperty("content").GetBytesFromBase64());
                return Status(201);
            }
            throw new InvalidOperationException(path);
        };
        var template = await client.CreateTemplateAsync(org, new("quest-a", "Projektstart", "# README",
            [new("src/start.cs", "// kode")], PublishPublicly: true), default);
        Assert.True(published);
        Assert.Equal("# README", uploads["README.md"]);
        Assert.Equal("// kode", uploads["src/start.cs"]);
        Assert.Equal("Projektstart", template.Description);
    }

    [Theory]
    [InlineData("../bad.txt", "a")]
    [InlineData(".env", "secret")]
    [InlineData(".github/workflows/test.yml", "name: example")]
    [InlineData("README.md", "conflict")]
    [InlineData("config.txt", "github_pat_EXAMPLE")]
    public async Task Unsafe_template_content_is_rejected_before_creation(string path, string content)
    {
        var github = new GitHub();
        var client = github.Client();
        var org = await Bind(client);
        var input = new CreateProjectTemplate("starter", null, "# Projekt", [new(path, content)]);
        var error = await Assert.ThrowsAsync<ClassroomGitHubException>(() => client.CreateTemplateAsync(org, input, default));
        Assert.Equal(400, error.StatusCode);
    }
}
