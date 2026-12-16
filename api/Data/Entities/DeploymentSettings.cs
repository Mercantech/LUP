namespace Mercantec.Tech.Api.Data.Entities;

// A display override never replaces an enrolment, a repository binding or a group grant.
public sealed class DeploymentLink
{
    public Guid Id { get; set; }
    public long? RepositoryId { get; set; }
    public string Repository { get; set; } = "";
    public Guid? ProjectId { get; set; }
    public int Version { get; set; } = 1;
}

// A teacher may attach an address to a project before it has Git, or to a standalone repo.
public sealed class ProjectDeploymentAddress
{
    public Guid Id { get; set; }
    public Guid? ProjectId { get; set; }
    public long? RepositoryId { get; set; }
    public string? Repository { get; set; }
    public string Url { get; set; } = "";
    public int Version { get; set; } = 1;
}
