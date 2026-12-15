using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Data.Entities;

public sealed class CtfLabPolicy : CtfLabSettings
{
    public int Id { get; set; } = 1;
}

// A submission is immutable. A revision gets a new id and requires separate approval.
public sealed class CtfLabVersion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerSub { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string State { get; set; } = "pending";
    public string? GitHubCommit { get; set; }
    public string? ArchiveSha256 { get; set; }
    public string RequestedDomains { get; set; } = "";
    public string ApprovedDomains { get; set; } = "";
    public string? ImageDigest { get; set; }
    public string? Feedback { get; set; }
    public DateTime SubmittedUtc { get; set; }
    public Guid? ReviewedBySub { get; set; }
    public DateTime? ReviewedUtc { get; set; }
}

// Id identifies the persistent workspace. SessionId rotates on each start.
public sealed class CtfLabSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SessionId { get; set; } = Guid.NewGuid();
    public string Kind { get; set; } = "";
    public Guid ActivityId { get; set; }
    public Guid OwnerId { get; set; }
    public Guid? TeamId { get; set; }
    public Guid RequestedBySub { get; set; }
    public Guid LabVersionId { get; set; }
    public string State { get; set; } = "queued";
    public DateTime RequestedUtc { get; set; }
    public DateTime LastActivityUtc { get; set; }
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? ExpiresUtc { get; set; }
    public DateTime? DeadlineUtc { get; set; }
    public DateTime? SavedUtc { get; set; }
    public DateTime? NextAttemptUtc { get; set; }
    public bool SaveFailed { get; set; }
    public long Revision { get; set; }
}
