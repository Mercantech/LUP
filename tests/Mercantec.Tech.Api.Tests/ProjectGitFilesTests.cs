using System.Text;
using System.Text.Json;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Tests;

public sealed partial class GitHubClassroomClientTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Directory_encodes_segments_sorts_folders_first_and_exposes_only_metadata(bool isPublic)
    {
        var github = new GitHub();
        var client = github.Client();
        var org = await Bind(client);
        const string folder = "src/C# & F?";
        github.Handle = (method, path, _, _) =>
        {
            Assert.Equal("GET", method);
            if (path == "/repositories/25") return Json(ReadmeRepo(!isPublic));
            Assert.Equal("/repos/school/quest-a/contents/src/C%23%20%26%20F%3F", path);
            return Json(new object[]
            {
                new { name = "a.cs", path = folder + "/a.cs", type = "file", size = 8, download_url = "secret", content = "secret" },
                new { name = "tests", path = folder + "/tests", type = "dir", size = 0 },
                new { name = "sub", path = folder + "/sub", type = "file", size = 0, submodule_git_url = "secret" }
            });
        };
        var directory = await client.ProjectFilesAsync(org, 25, isPublic, folder, default);
        Assert.Equal("trunk", directory.Branch);
        Assert.Equal(folder, directory.Path);
        Assert.False(directory.Truncated);
        Assert.Equal([new ProjectGitEntry("tests", "dir", 0), new("a.cs", "file", 8), new("sub", "submodule", 0)], directory.Entries);
        Assert.DoesNotContain("secret", JsonSerializer.Serialize(directory));
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            client.ProjectFilesAsync(org, 25, !isPublic, folder, default))).StatusCode);
    }

    [Fact]
    public async Task Empty_root_missing_folder_and_GitHub_limit_are_distinct()
    {
        var github = new GitHub();
        var client = github.Client();
        var org = await Bind(client);
        bool empty = true;
        github.Handle = (_, path, _, _) => path switch
        {
            "/repositories/25" => Json(ReadmeRepo()),
            "/repos/school/quest-a/commits" => Status(409),
            "/repos/school/quest-a/contents" when !empty =>
                Json(Enumerable.Range(0, 1000).Select(n => new { name = $"{n}", path = $"{n}", type = "file", size = n })),
            _ => Status(404)
        };
        var root = await client.ProjectFilesAsync(org, 25, false, "", default);
        Assert.Empty(root.Entries);
        Assert.False(root.Truncated);
        Assert.Equal(404, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            client.ProjectFilesAsync(org, 25, false, "missing", default))).StatusCode);
        empty = false;
        Assert.True((await client.ProjectFilesAsync(org, 25, false, "", default)).Truncated);
    }

    [Theory]
    [InlineData("/src")]
    [InlineData("src//test")]
    [InlineData("src/./test")]
    [InlineData("src/../other")]
    [InlineData("..\\other")]
    [InlineData("src/line\nbreak")]
    public async Task Invalid_paths_never_reach_the_repository(string path)
    {
        var client = new GitHub().Client();
        var org = await Bind(client);
        Assert.Equal(400, (await Assert.ThrowsAsync<ClassroomGitHubException>(() =>
            client.ProjectFileAsync(org, 25, true, path, default))).StatusCode);
    }

    [Fact]
    public async Task Preview_accepts_only_small_utf8_at_the_requested_path()
    {
        var github = new GitHub();
        var client = github.Client();
        var org = await Bind(client);
        const string name = "src/Hjælp.cs";
        const string text = "// Hjælp\r\n\tConsole.WriteLine(\"hej\");";
        var content = Encoding.UTF8.GetBytes(text);
        var actualPath = name;
        github.Handle = (_, path, _, _) => path switch
        {
            "/repositories/25" => Json(ReadmeRepo()),
            "/repos/school/quest-a/contents/src/Hj%C3%A6lp.cs" => Json(new { type = "file", path = actualPath,
                size = content.Length, encoding = "base64", content = Convert.ToBase64String(content) }),
            _ => throw new InvalidOperationException(path)
        };
        Task<ProjectGitFile> Preview() => client.ProjectFileAsync(org, 25, false, name, default);
        Assert.Equal(new ProjectGitFile("trunk", name, text), await Preview());
        actualPath = "other.cs";
        Assert.Equal(409, (await Assert.ThrowsAsync<ClassroomGitHubException>(Preview)).StatusCode);
        actualPath = name;
        content = [0xff];
        Assert.Equal(415, (await Assert.ThrowsAsync<ClassroomGitHubException>(Preview)).StatusCode);
        content = [97, 0, 98];
        Assert.Equal(415, (await Assert.ThrowsAsync<ClassroomGitHubException>(Preview)).StatusCode);
        content = new byte[128 * 1024 + 1];
        Assert.Equal(413, (await Assert.ThrowsAsync<ClassroomGitHubException>(Preview)).StatusCode);
    }
}
