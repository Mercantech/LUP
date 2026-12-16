using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Api.Notebooks;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/group-projects/{projectId:guid}/logbook")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ProjectLogbookController(AppDbContext db, TimeProvider? clock = null) : ControllerBase
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly ProjectAccess access = new(db);

    [HttpGet]
    public async Task<IActionResult> Get(Guid projectId, CancellationToken ct, Guid? memberId = null, DateOnly? date = null)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var today = NotebookPeriods.LocalDay(time.GetUtcNow());
        var period = await ProjectLogQuests.Periods(db, access.ReadableProjects(User).Where(p => p.Id == projectId))
            .SingleOrDefaultAsync(ct);
        if (period == null) return NotFound();
        if (!period.Paused && period.Includes(today, today))
            await ProjectLogQuests.EnsureAsync(db, projectId, today, ct);
        return await ViewDay(period, sub, today, memberId, date, ct);
    }

    private IQueryable<NotebookDocument> Pages(Guid projectId) =>
        db.NotebookDocuments.AsNoTracking().Where(p => p.Notebook!.ProjectId == projectId &&
            p.Kind == "project-member" && p.ProjectMembershipId != null && p.DeletedAtUtc == null);

    private async Task<IActionResult> ViewDay(ProjectLogPeriod period, Guid sub, DateOnly today,
        Guid? memberId, DateOnly? date, CancellationToken ct, bool awardedNow = false)
    {
        var projectId = period.ProjectId;
        var (start, end) = period.Bounds(today);
        var selectedDay = date ?? (today < start ? start : today > end ? end : today);
        var pages = await Pages(projectId).OrderBy(p => p.ProjectMemberLeft).ThenBy(p => p.Title).ThenBy(p => p.Id)
            .Select(p => new
            {
                p.Id, MemberId = p.ProjectMembershipId!.Value, p.Title, p.ProjectMemberLeft,
                Mine = !p.ProjectMemberLeft && db.LearningGroupMembers.Any(g => g.GroupId == projectId &&
                    g.MembershipId == p.ProjectMembershipId && g.Membership.UserSub == sub && g.Membership.HoldId == period.HoldId),
                Written = db.ProjectLogEntries.Any(e => e.PageId == p.Id && e.Day == today),
                Done = db.ProjectLogEntries.Any(e => e.PageId == p.Id && e.Day == today && e.QuestId != null)
            }).ToArrayAsync(ct);
        var selected = memberId == null ? pages.FirstOrDefault(p => p.Mine) ?? pages.FirstOrDefault()
            : pages.SingleOrDefault(p => p.MemberId == memberId);
        if (selected == null && memberId.HasValue) return NotFound();
        var rows = db.ProjectLogEntries.AsNoTracking().Where(e => e.PageId == (selected == null ? Guid.Empty : selected.Id));
        var entry = await rows.SingleOrDefaultAsync(e => e.Day == selectedDay, ct);
        var inPeriod = period.Includes(selectedDay, today);
        if (!inPeriod && entry == null) return BadRequest(new { error = "outside_logbook" });
        var days = await rows.OrderBy(e => e.Day).Select(e => new { e.Day, Done = e.QuestId != null }).ToListAsync(ct);
        var canWrite = selected?.Mine == true && !UserClaims.IsTeacher(User) &&
            selectedDay <= today && inPeriod && (entry == null || entry.AuthorSub == sub);
        var rewards = QuestRewards.DefaultsFor("daily");
        return Ok(new ProjectLogbook(projectId, today, start, end, period.Paused,
            pages.Select(p => new ProjectLogMember(p.MemberId, p.Title, p.Mine, p.ProjectMemberLeft, p.Written, p.Done)).ToArray(),
            selected?.MemberId, selectedDay, canWrite, entry?.Text ?? "", entry?.Version ?? 0, entry?.UpdatedAtUtc,
            days.Select(d => d.Day).ToArray(), days.Where(d => d.Done).Select(d => d.Day).ToArray(),
            selected?.Done ?? false, rewards.Xp, rewards.Gold, awardedNow));
    }

    [HttpPut]
    public async Task<IActionResult> Save(Guid projectId, SaveProjectLog input, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub || sub == Guid.Empty || UserClaims.IsTeacher(User)
            || !await access.CanEditAsync(projectId, User, ct)) return NotFound();
        if (input.Version < 0 || input.Text is not { Length: > 0 and <= SaveProjectLog.MaxLength } ||
            input.Text.Contains('\0') || !ProjectQuestWords.HasEnough(input.Text, 1))
            return BadRequest(new { error = "invalid_log_entry" });

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await ProjectLogQuests.LockAsync(db, projectId, ct);
        var now = time.GetUtcNow();
        var today = NotebookPeriods.LocalDay(now);
        var period = await ProjectLogQuests.Periods(db, access.EditableProjects(User).Where(p => p.Id == projectId))
            .SingleOrDefaultAsync(ct);
        if (period == null) return NotFound();
        var page = await Pages(projectId).Where(p => !p.ProjectMemberLeft && p.ProjectMembershipId == input.MemberId &&
            db.LearningGroupMembers.Any(m => m.GroupId == projectId && m.MembershipId == input.MemberId &&
                m.Membership.UserSub == sub && m.Membership.HoldId == period.HoldId))
            .Select(p => new { p.Id, p.Title }).SingleOrDefaultAsync(ct);
        if (page == null) return NotFound();
        if (input.Date > today || !period.Includes(input.Date, today))
            return Conflict(new { error = "outside_logbook" });
        var entry = await db.ProjectLogEntries.SingleOrDefaultAsync(e => e.PageId == page.Id && e.Day == input.Date, ct);
        if (entry != null && entry.AuthorSub != sub) return NotFound();
        var awarded = false;
        var text = input.Text.Trim();
        if (entry?.Text != text)
        {
            if ((entry?.Version ?? 0) != input.Version) return Conflict(new { error = "log_changed" });
            if (entry == null)
            {
                entry = new ProjectLogEntry { PageId = page.Id, Day = input.Date, AuthorSub = sub };
                db.ProjectLogEntries.Add(entry);
            }
            entry.Text = text;
            entry.UpdatedAtUtc = now;
            entry.Version++;
            if (entry.QuestId == null && input.Date == today && !period.Paused)
            {
                var quest = await ProjectLogQuests.GetOrCreateLockedAsync(db, period, today, ct);
                entry.QuestId = quest.Id;
                // Keep the journal text on the notebook page. The receipt only records
                // the date, which also makes later corrections independent of rewards.
                if (!await db.QuestGoldAwards.AnyAsync(a => a.QuestId == quest.Id && a.UserSub == sub, ct))
                {
                    await ProjectQuestAwards.ApproveAsync(db, quest, projectId, sub, now,
                        [new LearningMember(input.MemberId, sub, page.Title)], $"Projektlogbog · {today:dd.MM.yyyy}",
                        "Du har skrevet i din logbog i dag.", ct);
                    awarded = true;
                }
            }
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return await ViewDay(period, sub, today, input.MemberId, input.Date, ct, awarded);
    }
}
