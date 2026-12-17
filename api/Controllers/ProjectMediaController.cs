using System.Security.Cryptography;
using System.Text.Json;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Storage;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/projects/group/{projectId:guid}/media")]
public sealed class ProjectMediaController(AppDbContext db, IObjectStorage storage, GitHubClassroomClient? github = null) : ControllerBase
{
    private readonly ProjectAccess access = new(db);
    private readonly ProjectVideoRules rules = new(db);

    [HttpGet]
    public async Task<IActionResult> List(Guid projectId, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub || !await access.CanReadAsync(projectId, User, ct)) return NotFound();
        var holdId = await db.GroupProjects.Where(p => p.Id == projectId).Select(p => p.HoldId).SingleAsync(ct);
        var manage = await access.CanManageAsync(projectId, User, ct);
        var canUpload = !UserClaims.IsTeacher(User) && await access.CanEditAsync(projectId, User, ct);
        var applicable = await rules.View(rules.ForGroup(holdId, projectId)).ToArrayAsync(ct);
        var receipts = await db.ProjectMediaReceipts.AsNoTracking().Where(m => m.ProjectId == projectId)
            .ToDictionaryAsync(m => m.UploadId, ct);
        var versions = await db.ProjectMedia.AsNoTracking().Where(m => m.ProjectId == projectId)
            .OrderByDescending(m => m.Version).ToArrayAsync(ct);
        var ids = versions.Select(m => m.RevisionId).OfType<Guid>().ToArray();
        var revisions = await db.SubmissionRevisions.AsNoTracking().Where(r => ids.Contains(r.Id))
            .Include(r => r.Participants).Include(r => r.Feedback).AsSplitQuery().ToDictionaryAsync(r => r.Id, ct);
        var questIds = versions.Select(m => m.QuestId).OfType<Guid>().Distinct().ToArray();
        var awards = await db.QuestGoldAwards.AsNoTracking().Where(a => questIds.Contains(a.QuestId)).ToArrayAsync(ct);
        var memberships = await db.Memberships.Where(m => m.HoldId == holdId && m.UserSub == sub).Select(m => m.Id).ToArrayAsync(ct);
        var result = new List<ProjectMediaItem>();
        foreach (var media in versions)
        {
            var receipt = receipts[media.UploadId];
            var roster = JsonSerializer.Deserialize<LearningMember[]>(receipt.ParticipantsJson)!;
            var uploader = roster.Length == 0 ? receipt.TeacherName ?? "Underviser"
                : roster.FirstOrDefault(m => m.UserSub == receipt.UploadedBySub)?.DisplayName ?? "Gruppemedlem";
            var revision = revisions.GetValueOrDefault(media.RevisionId ?? Guid.Empty);
            if (!manage && revision != null && !revision.Participants.Any(p => p.UserSub == sub ||
                (p.UserSub == null && memberships.Contains(p.MembershipId)))) revision = null;
            var approval = revision?.Feedback.Single(f => f.AutomaticProjectVideo || f.AutomaticProjectQuest);
            var outcome = revision?.Feedback.Where(f => f.Decision != null).MaxBy(f => f.CreatedAtUtc)?.Decision;
            var participants = revision?.Participants.OrderBy(p => p.DisplayName).Select(p =>
            {
                var award = awards.FirstOrDefault(a => a.QuestId == media.QuestId && a.UserSub == p.UserSub);
                return new ProjectMediaParticipant(p.DisplayName, p.UserSub == null, award?.Xp ?? 0, award?.Gold ?? 0,
                    award != null && award.FeedbackId != approval!.Id);
            }).ToArray() ?? [];
            result.Add(new(media.FileAssetId, media.Kind, media.Title, media.Version, uploader, media.CreatedAtUtc,
                revision?.SubmissionId, revision?.Id, revision == null ? null : JsonSerializer.Deserialize<ProjectSubmissionRule>(receipt.RuleJson)?.Rule,
                outcome, approval?.CreatedAtUtc, participants, revision?.Feedback.Where(f => !f.AutomaticProjectVideo && !f.AutomaticProjectQuest && f.Text.Length > 0)
                    .OrderBy(f => f.CreatedAtUtc).Select(f => f.Text).ToArray() ?? [], approval?.Id,
                media.RevisionId != null && revision == null));
        }
        var processing = await db.FilePreviews.Where(f => f.State == "processing" &&
            db.ProjectMediaReceipts.Any(m => m.ProjectId == projectId && m.FileAssetId == f.FileId && m.State == "received"))
            .Select(f => f.FileId).ToArrayAsync(ct);
        var statuses = receipts.Values.Where(m => m.State == "received" ||
                (m.UploadedBySub == sub || manage) && m.State is "invalid" or "retry" or "rule_changed"
                && m.ReceivedAtUtc > DateTimeOffset.UtcNow.AddDays(-1)
                && !versions.Any(v => v.Kind == m.Kind && v.CreatedAtUtc > m.ReceivedAtUtc))
            .OrderByDescending(m => m.ReceivedAtUtc)
            .Select(m => new ProjectMediaStatus(m.UploadId, m.Title, processing.Contains(m.FileAssetId) ? "processing" : m.State,
                m.ReceivedAtUtc, m.State == "received" && (manage || m.UploadedBySub == sub))).ToArray();
        var paused = await db.ProjectHoldSettings.AnyAsync(s => s.HoldId == holdId && s.AutomationPaused, ct);
        return Ok(new ProjectMediaView(canUpload, applicable, result.ToArray(), statuses, paused, CanUploadImage: manage || canUpload,
            CanUploadVideo: manage || canUpload));
    }

    [HttpPost]
    [RequestSizeLimit(FilesController.MaxUploadBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = FilesController.MaxUploadBytes + 1024 * 1024)]
    public async Task<IActionResult> Upload(Guid projectId, [FromForm] Guid uploadId, [FromForm] string kind,
        [FromForm] string title, [FromForm] Guid? questId, IFormFile? file, CancellationToken ct)
    {
        var received = DateTimeOffset.UtcNow;
        var teacher = UserClaims.IsTeacher(User);
        if (UserClaims.GetSub(User) is not Guid sub || sub == Guid.Empty ||
            teacher && (kind is not ("image" or "video") || questId.HasValue)) return NotFound();
        var allowed = teacher ? access.ManageableProjects(User) : access.EditableProjects(User);
        var projects = allowed.Where(p => p.Id == projectId);
        if (!await projects.AnyAsync(ct)) return NotFound();
        if (!storage.IsConfigured) return StatusCode(503, new { error = "object_storage_disabled" });
        if (file == null || file.Length is <= 0 or > FilesController.MaxUploadBytes || uploadId == Guid.Empty
            || kind is not ("image" or "video") || kind == "image" && questId.HasValue ||
            string.IsNullOrWhiteSpace(title) || title.Length > 160 || title.Any(char.IsControl))
            return BadRequest(new { error = "invalid_project_media" });
        var name = Path.GetFileName(file.FileName.Replace('\\', '/')).Trim();
        if (name.Length is 0 or > 240 || name.Any(char.IsControl)) return BadRequest(new { error = "invalid_filename" });
        var type = FileTypePolicy.Classify(name);
        if (type?.Kind != kind) return BadRequest(new { error = "invalid_project_media" });

        var hold = await db.GroupProjects.Where(p => p.Id == projectId).Select(p => p.HoldId).SingleAsync(ct);
        if (!teacher && questId == null) await ProjectQuestDefaults.EnsureAsync(db, hold, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (questId is Guid target)
        {
            if (!await db.LearningQuests.AnyAsync(q => q.Id == target &&
                db.GroupProjects.Any(p => p.Id == projectId && p.HoldId == q.HoldId), ct))
                return Conflict(new { error = "project_rule_changed" });
            await QuestWriteLock.AcquireAsync(db, target, ct);
        }
        await db.LearningGroups.Where(g => g.Id == projectId).ExecuteUpdateAsync(s => s.SetProperty(g => g.Version, g => g.Version), ct);
        await db.GroupProjects.Where(p => p.Id == projectId).ExecuteUpdateAsync(s => s.SetProperty(p => p.Version, p => p.Version), ct);
        if (!await projects.AnyAsync(p => p.HoldId == hold, ct)) return NotFound();
        // Teacher media has no pupil roster and never gets a submission or reward.
        LearningMember[] members = teacher ? [] : await db.LearningGroupMembers.Where(m => m.GroupId == projectId && m.Membership.HoldId == hold)
            .Select(m => new LearningMember(m.MembershipId, m.Membership.UserSub, m.Membership.DisplayName ?? "Elev")).ToArrayAsync(ct);
        if (!teacher && !members.Any(m => m.UserSub == sub)) return NotFound();
        var existing = await db.ProjectMediaReceipts.AsNoTracking()
            .SingleOrDefaultAsync(m => m.ProjectId == projectId && m.UploadId == uploadId, ct);
        ProjectVideoRule? rule = null;
        if (!teacher && existing == null && kind == "video")
        {
            var candidates = rules.ForGroup(hold, projectId);
            if (questId is Guid chosen)
            {
                var quest = await candidates.SingleOrDefaultAsync(q => q.Id == chosen, ct);
                if (quest == null || !await new QuestAudienceAccess(db).CanParticipateAsync(quest, sub, projectId, ct))
                    return Conflict(new { error = "project_rule_changed" });
                rule = await rules.View(candidates.Where(q => q.Id == chosen)).SingleAsync(ct);
            }
            else if (await candidates.AnyAsync(ct)) return Conflict(new { error = "project_rule_changed" });
        }
        // Freeze the automatic rule beside the participant list. Keep QuestId as supplied
        // by the client so that repeating the same upload never turns into a different request.
        if (!teacher && existing == null && questId == null && await ProjectQuestAwards.MediaQuestAsync(db, hold, kind, ct) is { } automatic)
            rule = ProjectQuestAwards.MediaRule(automatic);
        // Freeze the roster immediately after the multipart body arrives. No row locks during decoding or storage I/O.
        await tx.CommitAsync(ct);
        await using var source = file.OpenReadStream();
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(source, ct));
        if (source.Position != file.Length) return BadRequest(new { error = "incomplete_upload" });
        if (existing != null) return Replay(existing, sub, hash, kind, title.Trim(), questId);
        source.Position = 0;
        await using var prepared = await ProjectMediaValidation.PrepareAsync(source, type.Value.Mime, ct);
        if (prepared == null) return BadRequest(new { error = "invalid_project_media" });
        var id = Guid.NewGuid();
        var key = $"files/{id:N}/project{(kind == "image" ? ".webp" : Path.GetExtension(name).ToLowerInvariant())}";
        var contentType = kind == "image" ? "image/webp" : type.Value.Mime;
        ProjectSubmissionRule? snapshot = null;
        if (rule != null)
        {
            // Capture HEAD before queueing conversion. A retry or a later push must not change this revision.
            var capture = new SubmissionRevision();
            if (kind == "video") await ProjectGitService.CaptureCommitAsync(db, github, projectId, capture, ct);
            snapshot = new ProjectSubmissionRule(rule, capture.GitHubCommitUrl, capture.GitHubCaptureStatus);
        }
        var receipt = new ProjectMediaReceipt
        {
            ProjectId = projectId, FileAssetId = id, UploadId = uploadId, UploadedBySub = sub, Kind = kind,
            TeacherName = teacher && UserClaims.EditorName(User) is { } author ? author : null,
            Title = title.Trim(), Hash = hash, ReceivedAtUtc = received, QuestId = questId,
            RuleJson = JsonSerializer.Serialize(snapshot), ParticipantsJson = JsonSerializer.Serialize(members)
        };
        var asset = new FileAsset
        {
            Id = id, HoldId = hold, OwnerSub = sub, Key = key, ContentType = contentType,
            OriginalName = kind == "image" ? Path.ChangeExtension(name, ".webp") : name,
            SizeBytes = prepared.Length, CreatedAtUtc = received
        };
        db.FileAssets.Add(asset);
        db.ProjectMediaReceipts.Add(receipt);
        try
        {
            var stored = await storage.PutAsync(key, prepared, contentType, ct);
            if (stored.SizeBytes != asset.SizeBytes)
            {
                await storage.DeleteAsync(key, CancellationToken.None);
                db.ChangeTracker.Clear();
                return BadRequest(new { error = "incomplete_upload" });
            }
            ct.ThrowIfCancellationRequested();
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            db.ChangeTracker.Clear();
            var winner = await db.ProjectMediaReceipts.AsNoTracking().SingleOrDefaultAsync(
                m => m.ProjectId == projectId && m.UploadId == uploadId, CancellationToken.None);
            if (winner?.FileAssetId != id) await storage.DeleteAsync(key, CancellationToken.None);
            if (winner == null) throw;
            return Replay(winner, sub, hash, kind, title.Trim(), questId);
        }
        if (kind == "image")
        {
            db.ChangeTracker.Clear();
            await new ProjectMediaPublication(db).PublishAsync(projectId, uploadId, ct);
            receipt.State = await db.ProjectMediaReceipts.Where(m => m.FileAssetId == id).Select(m => m.State).SingleAsync(ct);
        }
        return Replay(receipt, sub, hash, kind, title.Trim(), questId);
    }

    private IActionResult Replay(ProjectMediaReceipt m, Guid sub, string hash, string kind, string title, Guid? questId)
    {
        if (m.UploadedBySub != sub || m.Hash != hash || m.Kind != kind || m.Title != title || m.QuestId != questId)
            return Conflict(new { error = "project_upload_changed" });
        return Ok(new ProjectMediaStatus(m.UploadId, m.Title, m.State, m.ReceivedAtUtc, m.State == "received"));
    }

    // Reprocess the same bytes and receipt. Changing the file requires a new upload.
    [HttpPost("{uploadId:guid}/retry")]
    public async Task<IActionResult> Retry(Guid projectId, Guid uploadId, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub || !await access.CanReadAsync(projectId, User, ct)) return NotFound();
        var manage = await access.CanManageAsync(projectId, User, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var attempt = db.ProjectMediaReceipts.Where(m => m.ProjectId == projectId && m.UploadId == uploadId &&
            (m.UploadedBySub == sub || manage) && (m.State == "invalid" || m.State == "retry"));
        if (await attempt.ExecuteUpdateAsync(s => s.SetProperty(m => m.State, "received"), ct) != 1)
            return Conflict(new { error = "project_upload_changed" });
        var item = await db.ProjectMediaReceipts.AsNoTracking().SingleAsync(m => m.ProjectId == projectId && m.UploadId == uploadId, ct);
        if (item.ReceivedAtUtc <= DateTimeOffset.UtcNow.AddDays(-1) || !await db.FileAssets.AnyAsync(f => f.Id == item.FileAssetId, ct))
            return Conflict(new { error = "project_upload_changed" });
        var verified = ProjectMediaValidation.VerifiedVideoKey(item.FileAssetId);
        await db.FilePreviews.Where(p => p.FileId == item.FileAssetId && (p.State == "failed" ||
            p.State == "unsupported" || p.State == "ready" && p.StorageKey != verified)).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(true);
    }

    [HttpDelete("{uploadId:guid}")]
    public async Task<IActionResult> Cancel(Guid projectId, Guid uploadId, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub || !await access.CanReadAsync(projectId, User, ct)) return NotFound();
        var manage = await access.CanManageAsync(projectId, User, ct);
        var cancelled = await db.ProjectMediaReceipts.Where(m => m.ProjectId == projectId && m.UploadId == uploadId &&
            m.State == "received" && (m.UploadedBySub == sub || manage)).ExecuteUpdateAsync(s => s.SetProperty(m => m.State, "cancelled"), ct);
        return cancelled == 1 ? Ok(true) : Conflict(new { error = "project_upload_changed" });
    }
}
