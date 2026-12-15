using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Integrations.GitHub;

public sealed partial class GitHubClassroomClient
{
    private sealed record RenameResponse(RenameData? Data, RenameError[]? Errors);
    private sealed record RenameError(string? Type);
    private sealed record RenameData(RenameResult? Rename);
    private sealed record RenameResult(RenamedRepository? Repository);
    private sealed record RenamedRepository(string Id, string Name);

    internal async Task<ClassroomGitHubRepository> RenameProjectAsync(ClassroomGitHubOrganization org,
        Guid projectId, long repositoryId, string provisionName, bool isPublic, RenameProjectRepository input,
        Func<Task<bool>> stillAuthorized, CancellationToken ct)
    {
        if (!ProjectGitDefaults.IsDestination(org.OrganizationId, org.Login) || string.IsNullOrWhiteSpace(provisionName))
            throw new ClassroomGitHubException(409, "Kun projektets eget repository i Mercantec-GHC kan omdøbes.");
        if (!RenameProjectRepository.IsValid(input.Name))
            throw new ClassroomGitHubException(400, RenameProjectRepository.Hint);

        var token = await GetTokenAsync(org, ct);
        var marker = MarkerProtector(org, "repository", provisionName);
        async Task<Repository> VerifiedRepositoryAsync()
        {
            var repo = await OwnedRepositoryAsync(org, repositoryId, token, ct);
            if (!MatchesVisibility(repo, isPublic))
                throw new ClassroomGitHubException(409, "Repositoryets synlighed på GitHub svarer ikke til projektets indstillinger.");
            if (repo.IsTemplate || string.IsNullOrWhiteSpace(repo.NodeId) ||
                !Same(repo.FullName, $"{org.Login}/{repo.Name}") || !MatchesMarker(marker, repo.Description, projectId))
                throw new ClassroomGitHubException(409, "GitHub kunne ikke bekræfte projektets oprindelige repository.");
            return repo;
        }

        // If a previous request completed on GitHub only, or an admin renamed it there,
        // refresh the link and let the caller decide whether the requested name matches.
        var before = await VerifiedRepositoryAsync();
        if (before.FullName != input.ExpectedFullName || before.Name == input.Name) return Result(before);
        if (!await stillAuthorized())
            throw new ClassroomGitHubException(409, "Projektet eller din adgang er ændret. Hent projektet igen.");

        // Use the stable node ID so a different repository taking over the old URL is never the target.
        using var response = await SendAsync(HttpMethod.Post, "graphql", token, new
        {
            query = "mutation RenameProject($input: UpdateRepositoryInput!) { rename: updateRepository(input: $input) { repository { id name } } }",
            variables = new { input = new { repositoryId = before.NodeId, name = input.Name } }
        }, ct);
        var result = await ReadAsync<RenameResponse>(response, ct);
        if (result.Errors is { Length: > 0 } errors)
        {
            if (errors.Any(e => e.Type == "FORBIDDEN"))
                throw new ClassroomGitHubException(403, "GitHub-forbindelsen mangler adgang til at omdøbe projektets repository.");
            throw new ClassroomGitHubException(409, "GitHub afviste navnet. Det kan være i brug. Vælg et andet navn, eller kontrollér adgang på GitHub.");
        }
        if (result.Data?.Rename?.Repository is not { } target || target.Id != before.NodeId || target.Name != input.Name)
            throw new ClassroomGitHubException(502, "GitHub bekræftede ikke det nye navn. Synkronisér projektet igen.");
        return Result(await VerifiedRepositoryAsync());
    }
}
