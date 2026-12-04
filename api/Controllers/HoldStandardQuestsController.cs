using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize]
[Route("api/holds/{holdId:guid}/standard-quests")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class HoldStandardQuestsController(AppDbContext db, CourseAccess access) : ControllerBase
{
    private IQueryable<Hold> ManagedHold(Guid holdId) =>
        access.AccessibleHolds(User, manageOnly: true).Where(h => h.Id == holdId);

    private IQueryable<Guid> AddedIds(Guid holdId) => db.LearningQuests.AsNoTracking()
        .Where(q => q.HoldId == holdId && q.StandardQuestId != null).Select(q => q.StandardQuestId!.Value);

    [HttpGet]
    public async Task<IActionResult> List(Guid holdId, CancellationToken ct)
    {
        var hold = await ManagedHold(holdId).Select(h => new { h.TemplateSlug }).SingleOrDefaultAsync(ct);
        if (hold is null) return NotFound();

        var quests = await StandardQuestCopies.Catalog(db.StandardQuests.AsNoTracking()).ToArrayAsync(ct);
        return Ok(new HoldStandardQuestCatalog(hold.TemplateSlug, quests, await AddedIds(holdId).ToArrayAsync(ct)));
    }

    [HttpPost]
    public async Task<IActionResult> Add(Guid holdId, AddStandardQuests input, CancellationToken ct)
    {
        if (input.QuestIds is not { Length: > 0 } ids || ids.Contains(Guid.Empty))
            return BadRequest(new { error = "invalid_standard_quest_selection" });
        var requested = ids.Distinct().ToArray();

        // Hold-level lock keeps simultaneous imports and retries from creating duplicate copies.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await ManagedHold(holdId).ExecuteUpdateAsync(setters => setters.SetProperty(h => h.Name, h => h.Name), ct) != 1)
            return NotFound();

        var added = await AddedIds(holdId).Where(id => requested.Contains(id)).ToArrayAsync(ct);
        var remaining = requested.Except(added).ToArray();
        if (remaining.Length == 0) return Ok(new AddedStandardQuests(0));

        var matches = await db.StandardQuests.AsNoTracking().Where(q => remaining.Contains(q.Id))
            .OrderBy(q => q.Title).ThenBy(q => q.Id).ToArrayAsync(ct);
        if (matches.Length != remaining.Length)
            return Conflict(new { error = "standard_quest_changed" });

        db.LearningQuests.AddRange(matches.Select(q => StandardQuestCopies.Draft(holdId, q)));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(new AddedStandardQuests(matches.Length));
    }
}
