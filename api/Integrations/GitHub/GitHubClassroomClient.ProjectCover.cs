using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Integrations.GitHub;

public sealed partial class GitHubClassroomClient
{
    // Do not trust a cached public flag. A teacher could have made the repository
    // private or transferred it since the last sync. Neither request uses credentials.
    internal async Task<(string? Name, string? Readme)> PublicCoverSourceAsync(long id, string fullName,
        string? syncedSha, CancellationToken ct)
    {
        if (id <= 0) return default;
        var repo = await GetAsync<Repository>($"repositories/{Number(id)}", null, ct);
        if (repo.Id != id || repo.Owner == null || !ProjectGitDefaults.IsDestination(repo.Owner.Id, repo.Owner.Login)
            || !MatchesVisibility(repo, true) || !Same(fullName, repo.FullName)
            || !Same(fullName, $"{ProjectGitDefaults.Organization}/{repo.Name}")) return default;

        var path = RepositoryPath(fullName);
        if (syncedSha == null) return (repo.Name, null);
        // No ref means GitHub's current default branch. Never read a proposal, a
        // working branch, a linked file, or text that hasn't been synced in LUP.
        var file = await GetAsync<ContentFile>($"{path}/contents/README.md", null, ct);
        return (repo.Name, file.Path == "README.md" && file.Sha == syncedSha ? Decode(file) : null);
    }
}
