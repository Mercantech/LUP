using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/holds/{holdId:guid}/project-video")]
public sealed class ProjectVideoSettingsController(AppDbContext db, CourseAccess access) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(Guid holdId, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        var rules = new ProjectVideoRules(db);
        var quests = await rules.View(db.LearningQuests.AsNoTracking().Where(q => q.HoldId == holdId
            && q.SubmissionMode == "group" && q.ProjectRequirement == null)).ToArrayAsync(ct);
        var groups = await db.LearningGroups.AsNoTracking().Where(g => g.HoldId == holdId && db.GroupProjects.Any(p => p.Id == g.Id && !p.Archived))
            .OrderBy(g => g.Name).Select(g => new { g.Id, g.Name }).ToArrayAsync(ct);
        var paused = await db.ProjectHoldSettings.AnyAsync(s => s.HoldId == holdId && s.AutomationPaused, ct);
        var matches = quests.ToDictionary(q => q.QuestId, _ => new List<string>());
        foreach (var group in groups)
        {
            var ids = await rules.ForGroup(holdId, group.Id).Select(q => q.Id).ToArrayAsync(ct);
            foreach (var id in ids)
                if (matches.TryGetValue(id, out var names)) names.Add(group.Name);
        }
        return Ok(quests.Select(q => new ProjectVideoSetting(q, matches[q.QuestId].ToArray(), paused)).ToArray());
    }

    [HttpPut("{questId:guid}")]
    public async Task<IActionResult> Set(Guid holdId, Guid questId, SetProjectVideo input, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        var quest = await db.LearningQuests.SingleOrDefaultAsync(q => q.Id == questId && q.HoldId == holdId
            && q.SubmissionMode == "group" && q.ProjectRequirement == null, ct);
        if (quest == null) return NotFound();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await QuestWriteLock.AcquireAsync(db, questId, ct) == 0) return NotFound();
        await db.Entry(quest).ReloadAsync(ct);
        if (quest.HoldId != holdId || quest.SubmissionMode != "group" || quest.ProjectRequirement != null) return NotFound();
        // Keep the hold's automatic video quest in sync in the same SaveChanges.
        quest.ProjectVideo = input.Enabled;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(true);
    }
}
