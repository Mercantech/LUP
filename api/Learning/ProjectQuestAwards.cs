using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Learning;

/// <summary>Turn server-verified project activity into an ordinary group submission.
/// No client-provided word count, member list or approval is trusted.</summary>
internal static class ProjectQuestAwards
{
    private static IQueryable<LearningQuest> Enabled(AppDbContext db, Guid holdId, string requirement) =>
        db.LearningQuests.AsNoTracking().Where(q => q.HoldId == holdId && q.ProjectRequirement == requirement
            && q.Published && q.ProjectRuleEnabled != false && q.SubmissionMode == "group"
            && q.AudienceMode == "hold" && q.GroupSetId == null && !q.ProjectVideo
            && !db.ProjectHoldSettings.Any(s => s.HoldId == holdId && s.AutomationPaused)
            && (requirement != "video" || !db.LearningQuests.Any(v => v.HoldId == holdId && v.ProjectVideo)));

    internal static Task<LearningQuest?> MediaQuestAsync(AppDbContext db, Guid holdId, string kind, CancellationToken ct) =>
        Enabled(db, holdId, kind).SingleOrDefaultAsync(ct);

    internal static ProjectVideoRule MediaRule(LearningQuest quest) =>
        new(quest.Id, quest.Title, quest.DeadlineUtc, quest.RewardXp, quest.RewardGold, null, null, null,
            quest.AudienceMode, quest.Published, true);

    // Used by edits that already own a transaction. As in the upload flow, acquire the
    // quest lock before touching the group or project, including when a setting changes.
    internal static async Task LockDescriptionAsync(AppDbContext db, Guid holdId, CancellationToken ct)
    {
        if (await db.LearningQuests.Where(q => q.HoldId == holdId && q.ProjectRequirement == "description")
            .Select(q => (Guid?)q.Id).SingleOrDefaultAsync(ct) is Guid id)
            await QuestWriteLock.AcquireAsync(db, id, ct);
    }

    internal static Task DescriptionAsync(AppDbContext db, Guid projectId, Guid editor, CancellationToken ct) =>
        CheckTextAsync(db, projectId, "description", editor, null, ct);

    internal static Task ReadmeAsync(AppDbContext db, Guid projectId, Guid? editor, string sha, CancellationToken ct) =>
        CheckTextAsync(db, projectId, "readme", editor, sha, ct);

    private static async Task CheckTextAsync(AppDbContext db, Guid projectId, string requirement, Guid? editor,
        string? sha, CancellationToken ct)
    {
        var active = ProjectAccess.Active(db).Where(p => p.Id == projectId);
        if (await active.Select(p => (Guid?)p.HoldId).SingleOrDefaultAsync(ct) is not Guid holdId) return;
        if (sha != null) await ProjectQuestDefaults.EnsureAsync(db, holdId, ct);
        var candidates = Enabled(db, holdId, requirement);
        await using var tx = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(ct) : null;
        // A description edit already locks these three rows in the controller before saving.
        if (sha != null || tx != null)
        {
            if (await candidates.Select(q => (Guid?)q.Id).SingleOrDefaultAsync(ct) is not Guid key) return;
            await QuestWriteLock.AcquireAsync(db, key, ct);
            await db.LearningGroups.Where(g => g.Id == projectId).ExecuteUpdateAsync(
                update => update.SetProperty(g => g.Version, g => g.Version), ct);
            await db.GroupProjects.Where(p => p.Id == projectId).ExecuteUpdateAsync(
                update => update.SetProperty(p => p.Version, p => p.Version), ct);
        }
        var quest = await candidates.SingleOrDefaultAsync(ct);
        if (quest?.ProjectMinWords is not int target || target <= 0) return;
        var id = quest.Id;
        // Re-read after locking. A delayed poll must never redeem a README superseded
        // by a conflict, an open pull request, a deletion or a different commit.
        string? text;
        if (sha != null)
        {
            text = await db.ProjectRepositories.AsNoTracking()
                .Where(r => r.ProjectId == projectId && r.Status == "ready" && r.ReadmeStatus == "synced"
                    && r.ReadmeSha == sha && r.ReadmeBaselineSha != sha
                    && active.Any(p => !p.GitPaused && p.HoldId == holdId))
                .Select(r => r.ReadmeText).SingleOrDefaultAsync(ct);
        }
        else text = await active.Where(p => p.HoldId == holdId).Select(p => p.Description).SingleOrDefaultAsync(ct);
        var words = ProjectQuestWords.Count(text);
        if (words < target) return;

        var members = await db.LearningGroupMembers.Where(m => m.GroupId == projectId && m.Membership.HoldId == holdId)
            .Select(m => new LearningMember(m.MembershipId, m.Membership.UserSub, m.Membership.DisplayName ?? "Elev"))
            .ToArrayAsync(ct);
        if (members.Length == 0 || editor.HasValue && !members.Any(m => m.UserSub == editor)) return;

        var completed = db.SubmissionRevisions.Where(r => r.Submission.GroupId == projectId && r.Submission.QuestId == id
            && r.Feedback.Any(f => f.AutomaticProjectQuest && f.Decision == "approved"));
        var credited = await completed.SelectMany(r => r.Participants).Select(p => p.MembershipId).Distinct().ToArrayAsync(ct);
        if (members.All(m => credited.Contains(m.Id))) return;
        var evidence = sha == null ? $"Projektbeskrivelse · {words} ord" : $"README.md · {words} ord · GitHub SHA {sha}";
        // A new group member opening an already credited README is not a new edit.
        if (sha != null && await completed.AnyAsync(r => r.Text == evidence, ct)) return;
        await ApproveAsync(db, quest, projectId, editor ?? Guid.Empty, DateTimeOffset.UtcNow, members,
            evidence, $"Automatisk godkendt · {words} af mindst {target} ord i «{quest.Title}».", ct);
        if (tx != null) await tx.CommitAsync(ct);
    }

    /// <summary>The caller holds the quest write lock and owns the transaction.
    /// The participant snapshot is immutable even if a group changes during conversion.</summary>
    internal static async Task ApproveAsync(AppDbContext db, LearningQuest quest, Guid projectId, Guid editor,
        DateTimeOffset submittedAt, LearningMember[] members, string evidence, string message, CancellationToken ct,
        ProjectMediaVersion? media = null, ProjectSubmissionRule? capture = null)
    {
        var personal = quest.LogbookProjectId != null;
        if (personal && (quest.LogbookProjectId != projectId || members.Length != 1 || members[0].UserSub != editor))
            throw new InvalidOperationException("A logbook receipt must be personal to the writer.");
        var owner = personal ? $"u:{editor:N}" : $"g:{projectId:N}";
        var submission = await db.QuestSubmissions.SingleOrDefaultAsync(s => s.QuestId == quest.Id && s.OwnerKey == owner, ct);
        if (submission == null)
        {
            submission = new QuestSubmission
            {
                Id = Guid.NewGuid(), QuestId = quest.Id, GroupId = personal ? null : projectId, OwnerKey = owner, CreatedBySub = editor
            };
            db.QuestSubmissions.Add(submission);
        }
        var now = DateTimeOffset.UtcNow;
        submission.Version++;
        submission.State = "approved";
        submission.UpdatedAtUtc = now;
        var revision = new SubmissionRevision
        {
            Id = Guid.NewGuid(), Submission = submission, SubmissionId = submission.Id,
            Number = 1 + (await db.SubmissionRevisions.Where(r => r.SubmissionId == submission.Id)
                .MaxAsync(r => (int?)r.Number, ct) ?? 0),
            SubmittedAtUtc = submittedAt, SubmittedBySub = editor, Text = evidence,
            GitHubCommitUrl = capture?.GitHubCommitUrl, GitHubCaptureStatus = capture?.GitHubCaptureStatus
        };
        if (media != null)
        {
            revision.Files.Add(new() { FileAssetId = media.FileAssetId });
            media.QuestId = quest.Id;
            media.RevisionId = revision.Id;
            media.RewardGold = quest.RewardGold;
            media.RewardXp = quest.RewardXp;
            db.ProjectMedia.Add(media);
        }
        foreach (var member in members)
            revision.Participants.Add(new() { MembershipId = member.Id, UserSub = member.UserSub, DisplayName = member.DisplayName });
        var approval = new SubmissionFeedback
        {
            Id = Guid.NewGuid(), FileAssetId = media?.FileAssetId, AutomaticProjectVideo = media?.Kind == "video",
            AutomaticProjectQuest = quest.ProjectRequirement != null, Decision = "approved", Text = message, CreatedAtUtc = now
        };
        revision.Feedback.Add(approval);
        db.SubmissionRevisions.Add(revision);
        await db.SaveChangesAsync(ct);
        if (!await QuestApprovalRewards.TryAward(db, quest, revision, approval, ct, media))
            throw new InvalidOperationException("The project quest reward could not be credited.");
    }
}
