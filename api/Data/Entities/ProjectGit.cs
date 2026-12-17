namespace Mercantec.Tech.Api.Data.Entities;

public sealed class ProjectGitPolicy
{
    public Guid HoldId { get; set; }
    public Guid BindingId { get; set; }
    public bool AllowEmpty { get; set; }
    public bool Paused { get; set; }
    public bool AutoProvision { get; set; }
    public string TemplatesJson { get; set; } = "[]";
    public int Version { get; set; }
}

// The project key doubles as a stable provision key. Settings are frozen on confirmation.
public sealed class ProjectRepository
{
    public Guid ProjectId { get; set; }
    public Guid BindingId { get; set; }
    public string Status { get; set; } = "pending";
    public string? Error { get; set; }
    public string? Template { get; set; }
    // Frozen before the first network call, even if GitHub's reply never reaches LUP.
    public string? ProvisionName { get; set; }
    // Preserve the choice across retries, including reservations from before public projects.
    public bool IsPublic { get; set; }
    public long? RepositoryId { get; set; }
    public string? FullName { get; set; }
    public string? Url { get; set; }
    public string? DefaultBranch { get; set; }
    public long? TeamId { get; set; }
    public DateTimeOffset? CheckedUtc { get; set; }
    public int Version { get; set; }
    public string ReadmeStatus { get; set; } = "pending";
    public string? ReadmeSha { get; set; }
    public string? ReadmeBaselineSha { get; set; }
    public string? ReadmeText { get; set; }
    public string? ReadmeAuthor { get; set; }
    public bool ReadmeByTeacher { get; set; }
    public DateTimeOffset? ReadmeChangedUtc { get; set; }
    public DateTimeOffset? ReadmeCheckedUtc { get; set; }
    public string? PullRequestUrl { get; set; }
    public int? PullRequestNumber { get; set; }
}

// Internal attribution only. Store a fingerprint instead of an extra copy of a potentially private draft.
public sealed class ProjectGitIntervention
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid TeacherSub { get; set; }
    public string Action { get; set; } = "";
    public string? ContentHash { get; set; }
    public int? PullRequestNumber { get; set; }
    public DateTimeOffset RequestedUtc { get; set; }
    public DateTimeOffset? ConfirmedUtc { get; set; }
}

// Only memberships in the dedicated LUP team created by the provisioner are removable.
public sealed class ProjectGitGrant
{
    public Guid ProjectId { get; set; }
    public Guid UserSub { get; set; }
    public long GitHubId { get; set; }
    public string Status { get; set; } = "pending";
}
