using Mercantec.Tech.Api.Avatars;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Learning;

internal static class QuestApprovalRewards
{
    internal static async Task<bool> TryAward(AppDbContext db, LearningQuest quest,
        SubmissionRevision revision, SubmissionFeedback feedback, CancellationToken ct,
        ProjectMediaVersion? video = null)
    {
        // A later teacher approval must use the original video terms as well.
        if (video == null && revision.Feedback.Any(f => f.AutomaticProjectVideo))
            video = await db.ProjectMedia.AsNoTracking().SingleOrDefaultAsync(m => m.RevisionId == revision.Id, ct);
        var gold = video?.RewardGold ?? quest.RewardGold;
        var xp = video?.RewardXp ?? quest.RewardXp;
        var accounts = revision.Participants.Select(participant => participant.UserSub)
            .OfType<Guid>().ToHashSet();
        var unlinkedMemberships = revision.Participants.Where(participant => participant.UserSub is null)
            .Select(participant => participant.MembershipId).ToArray();
        if (unlinkedMemberships.Length > 0)
        {
            // A later account link can resolve the original membership without
            // adding new group members to the submitted snapshot.
            var linked = await db.Memberships.AsNoTracking()
                .Where(member => member.HoldId == quest.HoldId && unlinkedMemberships.Contains(member.Id)
                    && member.UserSub != null)
                .ToDictionaryAsync(member => member.Id, member => member.UserSub!.Value, ct);
            accounts.UnionWith(linked.Values);
            if (video != null)
                foreach (var participant in revision.Participants.Where(p => p.UserSub == null))
                    if (linked.TryGetValue(participant.MembershipId, out var linkedSub))
                        participant.UserSub = linkedSub;
        }

        foreach (var subject in accounts.Order())
        {
            var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO quest_gold_awards ("QuestId", "UserSub", "FeedbackId", "Gold", "Xp", "AwardedAtUtc")
                VALUES ({quest.Id}, {subject}, {feedback.Id}, {gold}, {xp}, {feedback.CreatedAtUtc})
                ON CONFLICT ("QuestId", "UserSub") DO NOTHING
                """, ct);
            if (inserted > 0 && !await AvatarWallet.TryAdjustGold(db, subject, gold, ct))
                return false;
            if (video != null)
            {
                // The normal Postgres trigger awards the uploader. The unique key
                // makes it safe to include the uploader when crediting the group.
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO account_badges ("Id","UserSub","BadgeId","Rank","Status","Evidence","UpdatedUtc","NoticeRead")
                    VALUES ({Guid.NewGuid()}, {subject}, 'first-submission', 1, 'earned', 'Din gruppe afleverede en demovideo på en quest.', {revision.SubmittedAtUtc.UtcDateTime}, false)
                    ON CONFLICT ("UserSub","BadgeId","Rank") DO NOTHING
                    """, ct);
            }
        }

        if (video != null) await db.SaveChangesAsync(ct);
        return true;
    }
}
