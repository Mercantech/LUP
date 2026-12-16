using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Learning;

internal static class QuestApprovalRewards
{
    internal static async Task RegisterAsync(AppDbContext db, LearningQuest quest,
        SubmissionRevision revision, SubmissionFeedback feedback, CancellationToken ct,
        ProjectMediaVersion? media = null)
    {
        var project = revision.Feedback.Any(f => f.AutomaticProjectVideo || f.AutomaticProjectQuest);
        // Keep the receipt's original terms when a participant links their account later.
        if (media == null && project && revision.Feedback.Any(f => f.FileAssetId != null))
            media = await db.ProjectMedia.AsNoTracking().SingleOrDefaultAsync(m => m.RevisionId == revision.Id, ct);
        var gold = media?.RewardGold ?? quest.RewardGold;
        var xp = media?.RewardXp ?? quest.RewardXp;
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
            if (project)
                foreach (var participant in revision.Participants.Where(p => p.UserSub == null))
                    if (linked.TryGetValue(participant.MembershipId, out var linkedSub))
                        participant.UserSub = linkedSub;
        }

        foreach (var subject in accounts.Order())
        {
            // The unique receipt belongs to the original participant, regardless
            // of later group, quest or membership changes. Only a claim pays it.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO quest_gold_awards ("QuestId", "UserSub", "FeedbackId", "Gold", "Xp", "AwardedAtUtc", "Title", "ClaimedAtUtc")
                VALUES ({quest.Id}, {subject}, {feedback.Id}, {gold}, {xp}, {feedback.CreatedAtUtc}, {quest.Title}, NULL)
                ON CONFLICT ("QuestId", "UserSub") DO NOTHING
                """, ct);
            if (project)
            {
                // The normal Postgres trigger awards the uploader. The unique key
                // makes it safe to include the uploader when crediting the group.
                var evidence = media?.Kind == "video" ? "Din gruppe afleverede en demovideo på en quest."
                    : quest.LogbookProjectId.HasValue ? "Du skrev i projektets logbog."
                    : "Din gruppe løste en projektquest.";
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO account_badges ("Id","UserSub","BadgeId","Rank","Status","Evidence","UpdatedUtc","NoticeRead")
                    VALUES ({Guid.NewGuid()}, {subject}, 'first-submission', 1, 'earned', {evidence}, {revision.SubmittedAtUtc.UtcDateTime}, false)
                    ON CONFLICT ("UserSub","BadgeId","Rank") DO NOTHING
                    """, ct);
            }
        }

        if (project) await db.SaveChangesAsync(ct);
    }
}
