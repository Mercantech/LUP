using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Learning;

// Share one short-lived, bounded read across all open tabs. Never cache a user's
// filtered result or keep a scoped database context in this singleton.
public sealed class AchievementFeed(TimeProvider clock)
{
    private sealed record Entry(Guid Subject, AchievementStory Story);
    private readonly SemaphoreSlim refresh = new(1, 1);
    private DateTimeOffset refreshAt;
    private Entry[] recent = [];
    private const int Limit = 60;

    public async Task<AchievementNews> ReadAsync(AppDbContext db, Guid viewer, CancellationToken ct)
    {
        await refresh.WaitAsync(ct);
        try
        {
            var now = clock.GetUtcNow();
            if (now >= refreshAt)
            {
                recent = await LoadAsync(db, now, ct);
                refreshAt = now.AddSeconds(12);
            }

            return new(now, recent.Where(e => e.Subject != viewer && e.Story.AwardedAtUtc > now - AchievementNews.Lifetime)
                .Take(Limit).Select(e => e.Story).ToArray());
        }
        finally { refresh.Release(); }
    }

    private static async Task<Entry[]> LoadAsync(AppDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var since = now - AchievementNews.Lifetime;
        var badges = await db.AccountBadges.AsNoTracking()
            .Where(b => b.Status == "earned" && b.UpdatedUtc > since.UtcDateTime && b.UpdatedUtc <= now.UtcDateTime)
            .OrderByDescending(b => b.UpdatedUtc).ThenBy(b => b.Id).Take(Limit)
            .Select(b => new { b.UserSub, b.UpdatedUtc, b.BadgeId, b.Rank }).ToArrayAsync(ct);

        // A receipt exists only after approval. Its timestamp never changes on claim.
        // Keep the UTC range and ordering in SQL also on SQLite (DateTimeOffset).
        var quests = await db.QuestGoldAwards.FromSql($"""
            SELECT * FROM quest_gold_awards
            WHERE "AwardedAtUtc" > {since} AND "AwardedAtUtc" <= {now}
            ORDER BY "AwardedAtUtc" DESC, "QuestId", "UserSub" LIMIT {Limit}
            """).AsNoTracking().Select(a => new { a.UserSub, a.AwardedAtUtc }).ToArrayAsync(ct);

        var subjects = badges.Select(b => b.UserSub).Union(quests.Select(q => q.UserSub)).ToArray();
        if (subjects.Length == 0) return [];

        var profiles = await db.ProfileNames.Where(p => subjects.Contains(p.UserSub))
            .ToDictionaryAsync(p => p.UserSub, p => p.DisplayName, ct);
        var accounts = await db.NotebookProfiles.Where(p => subjects.Contains(p.Sub))
            .ToDictionaryAsync(p => p.Sub, p => p.DisplayName, ct);
        var members = await db.Memberships.Where(m => m.UserSub.HasValue && subjects.Contains(m.UserSub.Value) && m.DisplayName != null)
            .GroupBy(m => m.UserSub!.Value).Select(g => new { Sub = g.Key, Name = g.Min(m => m.DisplayName) })
            .ToDictionaryAsync(m => m.Sub, m => m.Name, ct);
        string Name(Guid sub) => FirstName(profiles.GetValueOrDefault(sub)) ?? FirstName(accounts.GetValueOrDefault(sub))
            ?? FirstName(members.GetValueOrDefault(sub)) ?? "En elev";

        var stories = new List<Entry>();
        foreach (var b in badges)
        {
            if (BadgeCatalog.Find(b.BadgeId) is not { } badge || b.Rank < 1 || b.Rank > badge.Levels) continue;
            var at = new DateTimeOffset(DateTime.SpecifyKind(b.UpdatedUtc, DateTimeKind.Utc));
            stories.Add(new(b.UserSub, new(Name(b.UserSub), at, badge.Id, b.Rank)));
        }
        foreach (var quest in quests)
            stories.Add(new(quest.UserSub, new(Name(quest.UserSub), quest.AwardedAtUtc, null, 0)));

        return stories.OrderByDescending(e => e.Story.AwardedAtUtc).ToArray();
    }

    private static string? FirstName(string? value)
    {
        var first = value?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return first is { Length: > 0 and <= 36 } && char.IsLetter(first[0])
            && first.All(c => char.IsLetter(c) || c is '-' or '’' or (char)39) ? first : null;
    }
}
