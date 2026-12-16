namespace Mercantec.Tech.Contracts;

// Deployment history is fetched from Dokploy. Do not return titles, raw logs or provider objects.
public sealed record DeploymentEvent(string Status, DateTimeOffset? CreatedAt, DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt, string? Error)
{
    public DateTimeOffset? AttemptTime() => CreatedAt ?? StartedAt ?? FinishedAt;
    public DateTimeOffset? ReleaseTime() => FinishedAt ?? StartedAt ?? CreatedAt;
}

public sealed record DeploymentAddress(string Url, string State, DateTimeOffset? CheckedAt,
    double? ResponseMs, Guid? ManualId = null, int Version = 0);

public sealed record DeploymentService(string Key, string Name, string? Branch, string? Environment,
    DeploymentEvent? Latest, DeploymentAddress[] Addresses,
    DeploymentEvent[]? Recent = null, DeploymentEvent? LastSuccess = null);

public sealed record DeploymentRepository(string FullName, string Url, bool Manual, int Version,
    DeploymentService[] Services, DeploymentAddress[] Addresses);

public sealed record DeploymentProject(Guid? ProjectId, string Title, string? GroupName, string? HoldName,
    bool Archived, DeploymentRepository[] Repositories, DeploymentAddress[] Addresses);

public sealed record DeploymentOverview(DeploymentProject[] Projects, bool CanManage, bool DokployComplete,
    DateTimeOffset? FetchedAt, bool UptimeAvailable);

public sealed record SetDeploymentLink(string Repository, Guid? ProjectId, int Version);
public sealed record SaveDeploymentAddress(Guid? ProjectId, string? Repository, string Url, int Version = 0);
