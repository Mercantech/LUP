namespace Mercantec.Tech.Api.Data.Entities;

public sealed class CtfProfile
{
    public Guid UserSub { get; set; }
    public string Alias { get; set; } = "";
    public string AliasKey { get; set; } = "";
    public string RealName { get; set; } = "";
    public bool Hidden { get; set; }
}

// Answer access belongs to the challenge, not its current version. It outlives a review.
public sealed class CtfExclusion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserSub { get; set; }
    public Guid ChallengeId { get; set; }
}

// One row per participation and activity. Only store indexes of validated flags.
// Completed scores are immutable, even when the next solver's reward changes.
public sealed class CtfProgress
{
    public Guid ActivityId { get; set; }
    public Guid OwnerId { get; set; }
    public Guid ChallengeId { get; set; }
    public string FoundJson { get; set; } = "[]";
    public int Found { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public int Points { get; set; }
    public bool Personal { get; set; }
}
