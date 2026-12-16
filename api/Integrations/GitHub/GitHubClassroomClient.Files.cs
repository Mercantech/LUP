using System.Text;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Integrations.GitHub;

public sealed partial class GitHubClassroomClient
{
    private sealed record DirectoryItem(string Name, string Path, string Type, long Size, string? SubmoduleGitUrl);

    private static bool ValidGitName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name is not ("." or "..") &&
        !name.Any(c => c is '/' or '\\' || char.IsControl(c));

    private async Task<(string Branch, T? Content)> ProjectContentAsync<T>(ClassroomGitHubOrganization org,
        long repositoryId, bool expectedPublic, string path, CancellationToken ct) where T : class
    {
        string[] parts = path == "" ? [] : path.Split('/');
        if (path.Length > 1024 || !parts.All(ValidGitName))
            throw new ClassroomGitHubException(400, "Ugyldig sti i projektet.");

        var token = await GetTokenAsync(org, ct);
        var repo = await OwnedRepositoryAsync(org, repositoryId, token, ct);
        if (!MatchesVisibility(repo, expectedPublic))
            throw new ClassroomGitHubException(409, "Repoets synlighed på GitHub har ændret sig. Opdatér Git-forbindelsen.");
        if (string.IsNullOrWhiteSpace(repo.DefaultBranch))
            throw new ClassroomGitHubException(409, "Repositoryets standardgren er endnu ikke klar.");

        var url = RepositoryPath(repo.FullName) + "/contents";
        if (parts.Length > 0) url += "/" + string.Join('/', parts.Select(Uri.EscapeDataString));
        var content = await FindAsync<T>($"{url}?ref={Uri.EscapeDataString(repo.DefaultBranch)}", token, ct);
        // A newly created repository has no root until the first commit. A missing folder is not an empty repo.
        if (content is null && (path.Length > 0 || await LatestCommitAsync(repo, token, ct) != null))
            throw new ClassroomGitHubException(404, "Stien findes ikke længere på GitHub, eller der mangler læseadgang.");
        return (repo.DefaultBranch, content);
    }

    public async Task<ProjectGitDirectory> ProjectFilesAsync(ClassroomGitHubOrganization org, long repositoryId,
        bool expectedPublic, string path, CancellationToken ct)
    {
        var (branch, items) = await ProjectContentAsync<DirectoryItem[]>(org, repositoryId, expectedPublic, path, ct);
        if (items == null) return new(branch, path, []);
        var prefix = path == "" ? "" : path + "/";
        // GitHub's Contents API lists at most 1,000 entries. Never forward signed URLs or other remote fields.
        const int limit = 1000;
        var entries = items.Take(limit)
            .Where(item => item is { Type: "dir" or "file" or "symlink" or "submodule", Size: >= 0 } &&
                ValidGitName(item.Name) && item.Path == prefix + item.Name)
            .Select(item => new ProjectGitEntry(item.Name, item.SubmoduleGitUrl == null ? item.Type : "submodule", item.Size))
            .OrderByDescending(entry => entry.Type == "dir").ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return new(branch, path, entries, items.Length >= limit || entries.Length != items.Length);
    }

    public async Task<ProjectGitFile> ProjectFileAsync(ClassroomGitHubOrganization org, long repositoryId,
        bool expectedPublic, string path, CancellationToken ct)
    {
        if (path.Length == 0) throw new ClassroomGitHubException(400, "Vælg en fil.");
        var (branch, file) = await ProjectContentAsync<ContentFile>(org, repositoryId, expectedPublic, path, ct);
        if (file?.Path != path) throw new ClassroomGitHubException(409, "GitHub returnerede en anden fil end den valgte.");
        if (file.Size > ProjectGitFile.MaxBytes)
            throw new ClassroomGitHubException(413, "Filen er større end 128 KiB. Åbn den på GitHub.");
        const string unsupported = "LUP kan kun vise tekstfiler i UTF-8. Åbn filen på GitHub.";
        if (file is not { Type: "file", Encoding: "base64", Content: not null, Size: >= 0 })
            throw new ClassroomGitHubException(415, unsupported);
        try
        {
            var bytes = Convert.FromBase64String(file.Content);
            if (bytes.Length != file.Size) throw new ClassroomGitHubException(502, "GitHub returnerede en ufuldstændig fil.");
            var text = new UTF8Encoding(false, true).GetString(bytes);
            if (text.Any(c => char.IsControl(c) && c is not ('\t' or '\r' or '\n')))
                throw new ClassroomGitHubException(415, unsupported);
            return new(branch, path, text);
        }
        catch (Exception ex) when (ex is FormatException or DecoderFallbackException)
        {
            throw new ClassroomGitHubException(415, unsupported);
        }
    }
}
