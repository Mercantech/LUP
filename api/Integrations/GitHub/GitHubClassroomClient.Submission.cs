using System.Net;

namespace Mercantec.Tech.Api.Integrations.GitHub;

public sealed partial class GitHubClassroomClient
{
    private sealed record CommitReference(string Sha);

    public async Task<string?> GetSubmissionCommitAsync(ClassroomGitHubOrganization organization, long repositoryId, CancellationToken ct)
    {
        var token = await GetTokenAsync(organization, ct);
        var repository = await OwnedRepositoryAsync(organization, repositoryId, token, ct);
        return await LatestCommitAsync(repository, token, ct);
    }

    private async Task<string?> LatestCommitAsync(Repository repository, string token, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Get, RepositoryPath(repository.FullName) + "/commits?per_page=1",
            token, null, ct, allow: HttpStatusCode.Conflict);
        if (response.StatusCode == HttpStatusCode.Conflict) return null;
        var commits = await ReadAsync<CommitReference[]>(response, ct);
        if (commits.Length == 0) return null;
        var sha = commits[0].Sha;
        if (sha is not { Length: 40 or 64 } || !sha.All(char.IsAsciiHexDigit))
            throw new ClassroomGitHubException(502, "GitHub returnerede en ukendt commit-reference.");
        return $"{Result(repository).HtmlUrl}/commit/{sha}";
    }
}
