using System.Text.Json;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Storage;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Learning;

/// <summary>Publishes only validated files. A receipt can produce at most one immutable version.</summary>
public sealed class ProjectMediaPublication(AppDbContext db)
{
    public async Task PublishAsync(Guid projectId, Guid uploadId, CancellationToken ct)
    {
        var request = await db.ProjectMediaReceipts.AsNoTracking().SingleOrDefaultAsync(m =>
            m.ProjectId == projectId && m.UploadId == uploadId && m.State == "received", ct);
        if (request == null) return;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var saved = string.IsNullOrWhiteSpace(request.RuleJson)
            ? null : JsonSerializer.Deserialize<ProjectSubmissionRule>(request.RuleJson);
        if ((request.QuestId ?? saved?.Rule.QuestId) is Guid questId)
            await QuestWriteLock.AcquireAsync(db, questId, ct);
        // Keep external I/O outside the critical section. Acquire the same locks in the same order as receipt creation.
        await db.GroupProjects.Where(p => p.Id == projectId)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.Version, p => p.Version), ct);
        var claimed = await db.ProjectMediaReceipts.Where(m => m.ProjectId == projectId && m.UploadId == uploadId && m.State == "received")
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.State, "ready"), ct);
        if (claimed == 0) return;
        var project = await db.GroupProjects.AsNoTracking().SingleAsync(p => p.Id == projectId, ct);
        if (!await ProjectAccess.Active(db).AnyAsync(p => p.Id == projectId, ct))
        {
            await FailAsync(request, "rule_changed", ct);
            await tx.CommitAsync(ct);
            return;
        }
        if (request.Kind == "video")
        {
            var preview = await db.FilePreviews.AsNoTracking().SingleOrDefaultAsync(p => p.FileId == request.FileAssetId, ct);
            if (preview == null || preview.State is "processing" or "pending") return;
            if (preview.State != "ready" || preview.StorageKey != ProjectMediaValidation.VerifiedVideoKey(request.FileAssetId)
                || preview.SizeBytes <= 0 || preview.ContentType != "video/mp4")
            {
                await FailAsync(request, "invalid", ct);
                await tx.CommitAsync(ct);
                return;
            }
        }
        var media = new ProjectMediaVersion
        {
            Id = Guid.NewGuid(), ProjectId = request.ProjectId, UploadId = request.UploadId,
            Kind = request.Kind, FileAssetId = request.FileAssetId, Title = request.Title, QuestId = request.QuestId,
            CreatedAtUtc = request.ReceivedAtUtc,
            Version = 1 + (await db.ProjectMedia.Where(m => m.ProjectId == projectId && m.Kind == request.Kind)
                .MaxAsync(m => (int?)m.Version, ct) ?? 0)
        };
        LearningQuest? quest = null;
        var members = JsonSerializer.Deserialize<LearningMember[]>(request.ParticipantsJson) ?? [];
        if (request.QuestId is Guid id)
        {
            var rules = new ProjectVideoRules(db);
            var candidate = rules.Candidates(project.HoldId, projectId).Where(q => q.Id == id);
            var rule = await rules.View(candidate).SingleOrDefaultAsync(ct);
            // Group members may change during conversion. Check the original audience and the current rule without
            // substituting the current roster for the receipt's snapshot.
            if (request.Kind != "video" || rule == null || rule != saved?.Rule
                || !members.Any(m => m.UserSub == request.UploadedBySub)
                || rule.Audience == "groups" && !await db.QuestAudienceGroups.AnyAsync(a => a.QuestId == id && a.GroupId == projectId, ct)
                || rule.Audience == "students" && !await TargetsAllAsync(id, members, ct))
            {
                await FailAsync(request, "rule_changed", ct);
                await tx.CommitAsync(ct);
                return;
            }
            quest = await candidate.SingleAsync(ct);
        }
        else if (saved != null && members.Any(m => m.UserSub == request.UploadedBySub))
        {
            // An optional automatic goal may have been disabled while the video was
            // converted. Keep the valid project file but do not grant a changed rule.
            var automatic = await ProjectQuestAwards.MediaQuestAsync(db, project.HoldId, request.Kind, ct);
            if (automatic != null && saved.Rule == ProjectQuestAwards.MediaRule(automatic)) quest = automatic;
        }

        if (quest != null)
        {
            var name = media.Kind == "video" ? "Demovideo" : "Projektbillede";
            var message = media.Kind == "video"
                ? $"Automatisk godkendt via projektets demovideo til «{quest.Title}»."
                : $"Automatisk godkendt via projektbilledet til «{quest.Title}».";
            await ProjectQuestAwards.ApproveAsync(db, quest, projectId, request.UploadedBySub, request.ReceivedAtUtc,
                members, $"{name} · {request.Title} · version {media.Version}", message, ct, media, saved);
        }
        else
        {
            db.ProjectMedia.Add(media);
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
    }

    private Task<int> FailAsync(ProjectMediaReceipt receipt, string state, CancellationToken ct) =>
        db.ProjectMediaReceipts.Where(m => m.ProjectId == receipt.ProjectId && m.UploadId == receipt.UploadId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.State, state), ct);

    private async Task<bool> TargetsAllAsync(Guid questId, LearningMember[] members, CancellationToken ct)
    {
        var ids = members.Select(m => m.Id).ToArray();
        return await db.QuestAudienceMemberships.CountAsync(m => m.QuestId == questId && ids.Contains(m.MembershipId), ct) == ids.Length;
    }

    public async Task LinkAccountsAsync(CancellationToken ct)
    {
        // Both media and text milestones may include students who have not linked their
        // account yet. Only resolve original membership IDs, never the current group.
        var pending = await db.SubmissionFeedback.AsNoTracking().Where(f =>
            (f.AutomaticProjectVideo || f.AutomaticProjectQuest)
            && f.Revision.Participants.Any(p => p.UserSub == null && db.Memberships.Any(a =>
                a.Id == p.MembershipId && a.HoldId == p.Revision.Submission.Quest.HoldId && a.UserSub != null)))
            .OrderBy(f => f.Id).Take(50)
            .Select(f => new { f.Id, f.RevisionId, f.Revision.Submission.QuestId }).ToArrayAsync(ct);
        foreach (var item in pending)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await QuestWriteLock.AcquireAsync(db, item.QuestId, ct);
            var quest = await db.LearningQuests.AsNoTracking().SingleAsync(q => q.Id == item.QuestId, ct);
            var revision = await db.SubmissionRevisions.Include(r => r.Participants).Include(r => r.Feedback)
                .AsSplitQuery().SingleAsync(r => r.Id == item.RevisionId, ct);
            var approval = revision.Feedback.Single(f => f.Id == item.Id);
            if (await QuestApprovalRewards.TryAward(db, quest, revision, approval, ct))
                await tx.CommitAsync(ct);
            db.ChangeTracker.Clear();
        }
    }
}
