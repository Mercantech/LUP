namespace Mercantec.Tech.Api.Data.Entities;

// A new version is inserted for every save. The challenge points at the current draft,
// while a running contest keeps its reference to the original approved version.
public sealed class CtfWorkshopChallenge
{
    public Guid Id { get; set; }
    public Guid AuthorSub { get; set; }
    public int CurrentNumber { get; set; }
    public long Revision { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public ICollection<CtfVersion> Versions { get; set; } = [];
}

public sealed class CtfVersion
{
    public Guid Id { get; set; }
    public Guid ChallengeId { get; set; }
    public CtfWorkshopChallenge Challenge { get; set; } = null!;
    public Guid AuthorSub { get; set; }
    public int Number { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public bool Approved { get; set; }
    public string State { get; set; } = "draft";
    public Guid? ReviewerSub { get; set; }
    public string Title { get; set; } = "";
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public string Hint { get; set; } = "";
    public string Code { get; set; } = "";
    public string Link { get; set; } = "";
    public Guid? LabVersionId { get; set; }
    public bool LabWeb { get; set; }
    public bool LabTerminal { get; set; }
    public int StartPoints { get; set; }
    public int MinPoints { get; set; }
    public int Drop { get; set; }
    public int FlagCount { get; set; }
    public bool Dynamic { get; set; }
    public string Template { get; set; } = "";
    // These are server-only. Never serialize the entity as a participant response.
    public string FlagsJson { get; set; } = "[]";
    public string Seed { get; set; } = "";
    public string AssetsJson { get; set; } = "[]";
    public string ContentHash { get; set; } = "";
    public Guid? TesterSub { get; set; }
    public string VerifiedJson { get; set; } = "[]";
    public DateTime? TestedAtUtc { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
    public string Feedback { get; set; } = "";
    public bool NoticeRead { get; set; }
}

public sealed class CtfWorkshopAsset
{
    public Guid Id { get; set; }
    public Guid AuthorSub { get; set; }
    public string Name { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long Size { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
