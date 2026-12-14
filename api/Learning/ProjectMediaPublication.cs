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
        if (request.QuestId is Guid questId)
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
        if (request.QuestId is Guid id)
        {
            var rules = new ProjectVideoRules(db);
            var candidate = rules.Candidates(project.HoldId, projectId).Where(q => q.Id == id);
            var rule = await rules.View(candidate).SingleOrDefaultAsync(ct);
            var saved = JsonSerializer.Deserialize<ProjectSubmissionRule>(request.RuleJson)!;
            var revision = new SubmissionRevision
            {
                Id = Guid.NewGuid(), GitHubCommitUrl = saved.GitHubCommitUrl, GitHubCaptureStatus = saved.GitHubCaptureStatus
            };
            var members = JsonSerializer.Deserialize<LearningMember[]>(request.ParticipantsJson)!;
            // Group members may change during conversion. Check the original audience and the current rule without
            // substituting the current roster for the receipt's snapshot.
            if (request.Kind != "video" || rule == null || rule != saved.Rule
                || !members.Any(m => m.UserSub == request.UploadedBySub)
                || rule.Audience == "groups" && !await db.QuestAudienceGroups.AnyAsync(a => a.QuestId == id && a.GroupId == projectId, ct)
                || rule.Audience == "students" && !await TargetsAllAsync(id, members, ct))
            {
                await FailAsync(request, "rule_changed", ct);
                await tx.CommitAsync(ct);
                return;
            }
            var quest = await candidate.SingleAsync(ct);
            media.RewardGold = rule.RewardGold;
            media.RewardXp = rule.RewardXp;
            var owner = $"g:{projectId:N}";
            var submission = await db.QuestSubmissions.SingleOrDefaultAsync(s => s.QuestId == id && s.OwnerKey == owner, ct);
            if (submission == null)
            {
                submission = new QuestSubmission
                {
                    Id = Guid.NewGuid(), QuestId = id, GroupId = projectId, OwnerKey = owner, CreatedBySub = request.UploadedBySub
                };
                db.QuestSubmissions.Add(submission);
            }
            var now = DateTimeOffset.UtcNow;
            submission.Version++;
            submission.State = "approved";
            submission.UpdatedAtUtc = now;
            revision.Submission = submission;
            revision.SubmissionId = submission.Id;
            revision.Number = 1 + (await db.SubmissionRevisions.Where(r => r.SubmissionId == submission.Id)
                .MaxAsync(r => (int?)r.Number, ct) ?? 0);
            revision.SubmittedAtUtc = request.ReceivedAtUtc;
            revision.SubmittedBySub = request.UploadedBySub;
            revision.Text = $"Demovideo · {request.Title} · version {media.Version}";
            revision.Files.Add(new() { FileAssetId = media.FileAssetId });
            foreach (var member in members)
                revision.Participants.Add(new() { MembershipId = member.Id, UserSub = member.UserSub, DisplayName = member.DisplayName });
            var approval = new SubmissionFeedback
            {
                Id = Guid.NewGuid(), FileAssetId = media.FileAssetId, AutomaticProjectVideo = true,
                Decision = "approved", Text = $"Automatisk godkendt via projektets demovideo til «{rule.Title}».",
                CreatedAtUtc = now
            };
            revision.Feedback.Add(approval);
            db.SubmissionRevisions.Add(revision);
            media.RevisionId = revision.Id;
            db.ProjectMedia.Add(media);
            await db.SaveChangesAsync(ct);
            if (!await QuestApprovalRewards.TryAward(db, quest, revision, approval, ct, media))
                throw new InvalidOperationException("The project video reward could not be credited.");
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
        var pending = await db.ProjectMedia.AsNoTracking().Where(m => m.RevisionId != null &&
            db.SubmissionParticipants.Any(p => p.RevisionId == m.RevisionId && p.UserSub == null &&
                db.Memberships.Any(a => a.Id == p.MembershipId && a.HoldId == p.Revision.Submission.Quest.HoldId && a.UserSub != null)))
            .OrderBy(m => m.Version).Take(50).ToArrayAsync(ct);
        foreach (var media in pending)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var id = media.QuestId!.Value;
            await QuestWriteLock.AcquireAsync(db, id, ct);
            var quest = await db.LearningQuests.AsNoTracking().SingleAsync(q => q.Id == id, ct);
            var revision = await db.SubmissionRevisions.Include(r => r.Participants).Include(r => r.Feedback)
                .AsSplitQuery().SingleAsync(r => r.Id == media.RevisionId, ct);
            var approval = revision.Feedback.Single(f => f.AutomaticProjectVideo);
            if (await QuestApprovalRewards.TryAward(db, quest, revision, approval, ct, media))
                await tx.CommitAsync(ct);
            db.ChangeTracker.Clear();
        }
    }
}
