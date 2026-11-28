namespace Mercantec.Tech.Contracts;

public sealed record GitHubProfileState(IReadOnlyList<GitHubAccountSummary> Accounts, bool PublicProfileUnavailable = false);

public sealed record GitHubAccountSummary(
    long Id,
    string? Login,
    string? Name,
    DateTimeOffset LinkedAtUtc,
    DateTimeOffset? ProfileUpdatedAtUtc);
