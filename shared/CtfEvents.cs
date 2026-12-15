namespace Mercantec.Tech.Contracts;

public sealed record CtfEventSummary(Guid Id, string Title, string Description, DateTime StartsAtUtc, DateTime EndsAtUtc,
    bool TeamMode, string Formation, int MinTeamSize, int MaxTeamSize, int Version, bool CanManage, bool Registered,
    Guid? MyTeamId, string? MyTeamName, int MemberCount, int TeamCount, int ChallengeCount, bool Ready = false);

public sealed record CtfEventIndex(DateTime NowUtc, bool HasAlias, CtfEventSummary[] Events);

public sealed record CtfEventDetail(DateTime NowUtc, bool HasAlias, CtfEventSummary Event, CtfEventRoster[] Teams,
    CtfEventParticipant[] Participants, CtfEventChallenge[] Challenges);

public sealed record CtfEventRoster(Guid Id, string Name, string[] Aliases, bool Ready = false);
public sealed record CtfEventParticipant(Guid MembershipId, string Alias, string? RealName, Guid? TeamId);
public sealed record CtfEventChallenge(Guid VersionId, Guid ChallengeId, string Title, string Category, int Number,
    int StartPoints, int Drop, int MinPoints, int Flags, bool HasEnvironment, Guid? ActivityId, int? CurrentPoints, bool Released);
public sealed record CtfEventGroup(Guid GroupId, string Hold, string Name, CtfEventGroupMember[] Members);
public sealed record CtfEventGroupMember(Guid MembershipId, string Name, bool Linked, bool Assigned);

public sealed record CtfEventSave(string Title, string? Description, DateTime StartsAtUtc, DateTime EndsAtUtc,
    bool TeamMode, string Formation, int MinTeamSize, int MaxTeamSize, Guid[] VersionIds, int Version = 0);
public sealed record CtfEventTeamSave(string Name, Guid? GroupId = null, Guid[]? MembershipIds = null);
public sealed record CtfEventAssignment(Guid? TeamId, Guid? MembershipId = null, string? Alias = null);
public sealed record CtfEventRelease(Guid[] ActivityIds);
