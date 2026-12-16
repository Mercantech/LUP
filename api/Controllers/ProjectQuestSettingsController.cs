using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/projects/hold/{holdId:guid}/automatic-quests")]
public sealed class ProjectQuestSettingsController(AppDbContext db, CourseAccess access) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(Guid holdId, CancellationToken ct)
    {
        if (!await CanConfigure(holdId, ct)) return NotFound();
        var rules = await ProjectQuestDefaults.Rules(db, holdId).AsNoTracking().ToArrayAsync(ct);
        return Ok(ProjectQuestDefaults.Read(rules, await ProjectQuestDefaults.CustomVideoAsync(db, holdId, ct)));
    }

    [HttpPut]
    public async Task<IActionResult> Save(Guid holdId, ProjectQuestSettings input, CancellationToken ct)
    {
        if (!await CanConfigure(holdId, ct)) return NotFound();
        if (!ProjectQuestDefaults.Valid(input.Options)) return BadRequest(new { error = "invalid_readme_words" });
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await ProjectQuestDefaults.LockAsync(db, holdId, ct);
        if (!await CanConfigure(holdId, ct)) return NotFound();
        var rules = await ProjectQuestDefaults.Rules(db, holdId).ToArrayAsync(ct);
        var current = ProjectQuestDefaults.Read(rules, await ProjectQuestDefaults.CustomVideoAsync(db, holdId, ct));
        if (input.Version != current.Version || input.CustomVideo != current.CustomVideo)
            return Conflict(new { error = "project_quests_changed" });
        var next = current with { Version = current.Version + 1, Options = input.Options };
        ProjectQuestDefaults.Apply(db, holdId, next.Options, next.Version, current.CustomVideo, rules);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { error = "project_quests_changed" }); }
        await tx.CommitAsync(ct);
        return Ok(next);
    }

    private Task<bool> CanConfigure(Guid holdId, CancellationToken ct) =>
        access.AccessibleHolds(User, manageOnly: true).AnyAsync(h => h.Id == holdId && !h.Archived, ct);
}
