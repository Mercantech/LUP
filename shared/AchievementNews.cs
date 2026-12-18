namespace Mercantec.Tech.Contracts;

// No account, hold, quest or submission identifiers leave the feed.
public sealed record AchievementNews(DateTimeOffset Now, AchievementStory[] Stories)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
}

public sealed record AchievementStory(string FirstName, DateTimeOffset AwardedAtUtc, string? BadgeId, int Rank);
