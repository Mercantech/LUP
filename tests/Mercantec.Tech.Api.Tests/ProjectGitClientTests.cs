using System.Text;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GitHubClassroomClientTests
{
    private static object ReadmeRepo() => new
    {
        id = 25, name = "quest-a", full_name = "school/quest-a", owner = new { id = 13, login = "school" }, default_branch = "trunk"
    };

    private static object ReadmeFile(string text, string sha) => new
    {
        type = "file", path = "README.md", encoding = "base64", size = text.Length, sha,
        content = Convert.ToBase64String(Encoding.UTF8.GetBytes(text))
    };

    [Fact]
    public async Task Readme_uses_branch_and_sha_detects_competing_edits_and_retries_without_an_extra_commit()
    {
        var github = new GitHub();
        var client = github.Client();
        var org = await Bind(client);
        var text = "Skabelon";
        var sha = new string('a', 40);
        var commits = 0;
        github.Handle = (method, path, body, _) =>
        {
            if (path == "/repositories/25") return Json(ReadmeRepo());
            if (path.EndsWith("/commits")) return Json(Array.Empty<object>());
            if (path.EndsWith("/contents/README.md"))
            {
                if (method == "GET") return Json(ReadmeFile(text, sha));
                Assert.Equal("trunk", body.GetProperty("branch").GetString());
                Assert.Equal(sha, body.GetProperty("sha").GetString());
                Assert.Contains("Maja", body.GetProperty("message").GetString());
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
            if (path == "/repositories/25") return Json(ReadmeRepo());
            if (path.EndsWith("/commits")) return Json(Array.Empty<object>());
            if (path.EndsWith("/commits/trunk")) return Json(new { sha });
            if (path.Contains("/git/ref/heads")) return Status(404);
            if (path.EndsWith("/git/refs")) return Status(201);
            if (path.EndsWith("/contents/README.md"))
            {
                if (method == "GET") return empty ? Status(404) : Json(ReadmeFile(merged ? "ny" : "før", sha));
                if (body.GetProperty("branch").GetString() == "trunk") return Status(403);
                writes++;
                return Status(200);
            }
            if (path.EndsWith("/pulls")) return method == "POST" ? Json(new { number = 4 }) : Json(Array.Empty<object>());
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
    public async Task Template_is_created_privately_and_published_only_after_the_readme_and_start_files()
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
                Assert.True(body.GetProperty("private").GetBoolean());
                Assert.False(body.GetProperty("auto_init").GetBoolean());
                description = body.GetProperty("description").GetString();
                return Json(Repo(description));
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
                    owner = new { id = 13, login = "school" }, @private = true });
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
            [new("src/start.cs", "// kode")]), default);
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
