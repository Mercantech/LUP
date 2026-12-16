namespace Mercantec.Tech.Contracts;

// Every date in the project period has one slot per member page. Only the
// selected text is transferred, even for long courses and large groups.
public sealed record ProjectLogbook(Guid ProjectId, DateOnly Today, DateOnly StartsOn, DateOnly EndsOn,
    bool AutomationPaused, ProjectLogMember[] Members, Guid? MemberId, DateOnly Date, bool CanWrite,
    string Text, int Version, DateTimeOffset? UpdatedAtUtc, DateOnly[] WrittenDays, DateOnly[] CompletedDays,
    bool CompletedToday, int RewardXp, int RewardGold, bool AwardedNow = false);

public sealed record ProjectLogMember(Guid Id, string Name, bool IsMe, bool Former, bool WrittenToday, bool CompletedToday);

public sealed record SaveProjectLog(Guid MemberId, DateOnly Date, string Text, int Version)
{
    public const int MaxLength = 10000;
}
