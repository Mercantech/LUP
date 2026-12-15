namespace Mercantec.Tech.Api.Data.Entities;

public sealed class CtfEvent
{
    public Guid Id { get; set; }
    public Guid OwnerSub { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public DateTime StartsAtUtc { get; set; }
    public DateTime EndsAtUtc { get; set; }
    public bool TeamMode { get; set; }
    public string Formation { get; set; } = "self";
    public int MinTeamSize { get; set; } = 2;
    public int MaxTeamSize { get; set; } = 4;
    public int Version { get; set; }
}

public sealed class CtfTeam
{
    public Guid Id { get; set; }
    public Guid EventId { get; set; }
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public Guid? SourceGroupId { get; set; }
}

// Keep closed periods. A change of team must not erase a previous member's exclusion.
public sealed class CtfEventMember
{
    public Guid Id { get; set; }
    public Guid EventId { get; set; }
    public Guid UserSub { get; set; }
    public Guid? TeamId { get; set; }
    public DateTime JoinedAtUtc { get; set; }
    public DateTime? LeftAtUtc { get; set; }
    public Guid JoinedBySub { get; set; }
    public Guid? LeftBySub { get; set; }
}

// Competition and training use distinct progress, flags and files, even for the same version.
public sealed class CtfActivity
{
    public Guid Id { get; set; }
    public Guid? EventId { get; set; }
    public Guid ChallengeId { get; set; }
    public Guid VersionId { get; set; }
    public int AwardCount { get; set; }
    public int? FrozenPoints { get; set; }
    public DateTime? ReleasedAtUtc { get; set; }
    public Guid? SourceActivityId { get; set; }
}
