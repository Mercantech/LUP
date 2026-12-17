using System.Security.Cryptography;
using System.Text;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Integrations.GitHub;

public sealed partial class GitHubClassroomClient
{
    private sealed record ContentFile(string Type, string Sha, string Encoding, string Content, int Size, string? Path);
    private sealed record AuthorInfo(string? Name, DateTimeOffset? Date);
    private sealed record CommitInfo(AuthorInfo? Author, string? Message);
    private sealed record ReadmeCommit(CommitInfo? Commit);
    private sealed record Pull(int Number, string State, bool? Merged = null, DateTimeOffset? MergedAt = null);

    private static string Decode(ContentFile file)
    {
        if (file is not { Type: "file", Encoding: "base64", Size: <= 262144 } || file.Content is null ||
            file.Sha is not { Length: 40 or 64 } || !file.Sha.All(char.IsAsciiHexDigit))
            throw new ClassroomGitHubException(409, "README skal være en almindelig UTF-8-fil på højst 256 KB.");
        try { return new UTF8Encoding(false, true).GetString(Convert.FromBase64String(file.Content)); }
        catch (Exception ex) when (ex is FormatException or DecoderFallbackException)
        { throw new ClassroomGitHubException(409, "README kunne ikke læses som UTF-8."); }
    }

    private async Task<ContentFile?> ReadContentAsync(string path, string branch, string token, CancellationToken ct)
    {
        var file = await FindAsync<ContentFile>($"{path}/contents/README.md?ref={Uri.EscapeDataString(branch)}", token, ct);
        if (file is not null && file.Path != "README.md")
            throw new ClassroomGitHubException(409, "GitHub returnerede en anden fil end README.md.");
        return file;
    }

    // Reading never writes to Git. Re-fetch the stable repository ID and default branch before every edit.
    public async Task<ProjectReadme> ReadmeAsync(ClassroomGitHubOrganization org, long repositoryId, string author,
        SaveProjectReadme? edit, int? pendingPull, CancellationToken ct, bool? expectedPublic = null, Func<Task>? beforeWrite = null)
    {
        var token = await GetTokenAsync(org, ct);
        var repo = await OwnedRepositoryAsync(org, repositoryId, token, ct);
        if (edit != null && expectedPublic is bool isPublic && !MatchesVisibility(repo, isPublic))
            throw new ClassroomGitHubException(409, "GitHubs synlighed svarer ikke til projektets indstillinger. README er ikke sendt.");
        // Never include a student's LUP identity in public commit messages or pull requests.
        if (!MatchesVisibility(repo, false)) author = "";
        var path = RepositoryPath(repo.FullName);
        if (string.IsNullOrWhiteSpace(repo.DefaultBranch))
            throw new ClassroomGitHubException(409, "Repositoryets standardsgren er endnu ikke klar.");
        var branch = repo.DefaultBranch;
        var file = await ReadContentAsync(path, branch, token, ct);
        var text = file is null ? null : Decode(file);
        var status = file is null ? "missing" : "synced";
        string? info = null;
        int? declined = null;
        if (pendingPull is int number)
        {
            var pull = await GetAsync<Pull>($"{path}/pulls/{number}", token, ct);
            if (pull.State != "open")
            {
                if (edit == null && pull.Merged != true && pull.MergedAt == null)
                {
                    status = "declined";
                    info = "Ændringsforslaget blev lukket uden at blive flettet. Du kan hente teksten fra forslaget på GitHub.";
                    declined = number;
                }
                pendingPull = null;
            }
        }
        if (edit is not null && text != edit.Text)
        {
            if (edit.Text is null || Encoding.UTF8.GetByteCount(edit.Text) > 262144 || edit.Text.Contains('\0'))
                throw new ClassroomGitHubException(400, "README må højst fylde 256 KB og skal være ren tekst.");
            if (edit.Branch != branch || edit.Sha != file?.Sha)
                status = "conflict";
            else if (pendingPull is not null)
                info = "Færdigbehandl det åbne ændringsforslag på GitHub først.";
            else if (edit.PullRequest)
            {
                if (beforeWrite != null) await beforeWrite();
                pendingPull = await ProposeReadmeAsync(repo, path, branch, edit, author, token, ct);
            }
            else
            {
                if (beforeWrite != null) await beforeWrite();
                try { await PutReadmeAsync(path, branch, edit, author, token, ct); }
                catch (ClassroomGitHubException e) when (e.StatusCode is 403 or 409)
                {
                    status = "blocked";
                    info = "GitHub afviste direkte redigering. Opret et ændringsforslag ved grenbeskyttelse, eller kontrollér rettighederne.";
                }
                // Compare GitHub's acknowledged state, including races after PUT and unknown outcomes on retry.
                file = await ReadContentAsync(path, branch, token, ct);
                text = file == null ? null : Decode(file);
                if (text == edit.Text) { status = "synced"; info = null; }
                else if (file?.Sha != edit.Sha) { status = "conflict"; info = null; }
                else if (status != "blocked") status = "error";
            }
        }
        AuthorInfo? last = null;
        if (file != null)
        {
            var commits = await GetAsync<ReadmeCommit[]>($"{path}/commits?sha={Uri.EscapeDataString(branch)}&path=README.md&per_page=1", token, ct);
            var commit = commits.FirstOrDefault()?.Commit;
            last = commit?.Author;
            if (last != null && commit?.Message is { } msg && msg.StartsWith("LUP · README · ", StringComparison.Ordinal))
                last = last with { Name = msg["LUP · README · ".Length..].Split('\n')[0] };
        }
        if (pendingPull.HasValue && status != "conflict") status = "approval";
        var reference = pendingPull ?? declined;
        return new(status, branch, file?.Sha, text, last?.Name, last?.Date, DateTimeOffset.UtcNow,
            reference is null ? null : $"{Result(repo).HtmlUrl}/pull/{reference.Value}", info);
    }

    private static string ReadmeTitle(string author) => string.IsNullOrWhiteSpace(author)
        ? "LUP · README" : "LUP · README · " + author.ReplaceLineEndings(" ");

    private async Task PutReadmeAsync(string path, string branch, SaveProjectReadme edit, string author, string token, CancellationToken ct)
    {
        var message = ReadmeTitle(author);
        var content = Convert.ToBase64String(Encoding.UTF8.GetBytes(edit.Text));
        object body = edit.Sha == null ? new { message, content, branch } : new { message, content, branch, sha = edit.Sha };
        using var response = await SendAsync(HttpMethod.Put, path + "/contents/README.md", token, body, ct);
    }

    private async Task<int> ProposeReadmeAsync(Repository repo, string path, string branch, SaveProjectReadme edit,
        string author, string token, CancellationToken ct)
    {
        var key = SHA256.HashData(Encoding.UTF8.GetBytes($"{branch}\n{edit.Sha}\n{edit.Text}"));
        var head = "lup-readme-" + Convert.ToHexString(key)[..24].ToLowerInvariant();
        var open = await GetAsync<Pull[]>($"{path}/pulls?state=open&head={repo.Owner.Login}%3A{head}", token, ct);
        if (open.Length > 0) return open[0].Number;
        var start = await GetAsync<CommitReference>($"{path}/commits/{Uri.EscapeDataString(branch)}", token, ct);
        if (await FindAsync<CommitReference>($"{path}/git/ref/heads/{head}", token, ct) is null)
        {
            using var create = await SendAsync(HttpMethod.Post, path + "/git/refs", token, new { @ref = $"refs/heads/{head}", sha = start.Sha }, ct);
        }
        var actual = await ReadContentAsync(path, head, token, ct);
        if (actual == null || Decode(actual) != edit.Text)
        {
            if (actual?.Sha != edit.Sha) throw new ClassroomGitHubException(409, "Grenen er ændret. Hent seneste README og gennemgå forskellene.");
            await PutReadmeAsync(path, head, edit, author, token, ct);
        }
        using var response = await SendAsync(HttpMethod.Post, path + "/pulls", token,
            new { title = ReadmeTitle(author), head, @base = branch, body = "Ændring fra LUP-projektet." }, ct);
        return (await ReadAsync<Pull>(response, ct)).Number;
    }
}
