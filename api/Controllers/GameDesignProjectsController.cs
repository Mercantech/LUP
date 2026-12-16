using System.Data;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/projects/game-design"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class GameDesignProjectsController(AppDbContext db, CourseAccess access) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Holds(CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var managed = access.AccessibleHolds(User, true);
        var visible = new QuestAudienceAccess(db).Readable(db.LearningQuests.Where(q => q.GameDesignSlot != null && q.ProjectRequirement == null), sub);
        return Ok(await db.Hold.Where(h => managed.Any(m => m.Id == h.Id) || visible.Any(q => q.HoldId == h.Id))
            .OrderBy(h => h.Name).Select(h => new ProjectHold(h.Id, h.Name)).ToArrayAsync(ct));
    }

    [HttpGet("{holdId:guid}")]
    public async Task<IActionResult> Detail(Guid holdId, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var hold = await access.AccessibleHolds(User).Where(h => h.Id == holdId)
            .Select(h => new { h.Name, h.ForloebId }).SingleOrDefaultAsync(ct);
        if (hold is null) return NotFound();
        var manage = await access.CanManageAsync(holdId, User, ct);
        var candidates = db.LearningQuests.Where(q => q.HoldId == holdId && q.ProjectRequirement == null);
        var selected = candidates.Where(q => q.GameDesignSlot != null);
        if (!manage) selected = new QuestAudienceAccess(db).Readable(selected, sub);
        var quests = await selected.OrderBy(q => q.GameDesignSlot)
            .Select(q => new ProjectQuestOption(q.Id, q.Title, q.Published)).ToArrayAsync(ct);
        if (!manage && quests.Length == 0) return NotFound();

        var receipts = new Dictionary<Guid, ProjectReceipt[]>();
        if (!manage)
        {
            var questIds = quests.Select(q => q.Id).ToArray();
            var memberships = db.Memberships.Where(m => m.HoldId == holdId && m.UserSub == sub).Select(m => m.Id);
            var revisions = await db.SubmissionRevisions.Where(r => questIds.Contains(r.Submission.QuestId)
                && r.Participants.Any(p => p.UserSub == sub || p.UserSub == null && memberships.Contains(p.MembershipId)))
                .Select(r => new { r.Submission.QuestId, r.SubmissionId, r.Number, r.SubmittedAtUtc }).ToArrayAsync(ct);
            receipts = revisions.GroupBy(r => r.QuestId).ToDictionary(g => g.Key, g => g.GroupBy(r => r.SubmissionId)
                .Select(s => s.MaxBy(r => r.Number)!).OrderByDescending(r => r.SubmittedAtUtc)
                .Select(r => new ProjectReceipt(r.SubmissionId, r.Number, r.SubmittedAtUtc)).ToArray());
        }
        var options = manage ? await candidates.OrderBy(q => q.Title)
            .Select(q => new ProjectQuestOption(q.Id, q.Title, q.Published)).ToArrayAsync(ct) : [];
        return Ok(new GameDesignProject(hold.ForloebId, hold.Name, manage, quests.Select(q =>
            new ProjectQuest(q.Id, q.Title, q.Published, receipts.GetValueOrDefault(q.Id) ?? [])).ToArray(), options));
    }

    [HttpPut("{holdId:guid}")]
    public async Task<IActionResult> Save(Guid holdId, SaveProjectQuests request, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        if (request.Selected is not { Length: 3 } || request.Selected.Distinct().Count() != 3
            || request.Previous is null || request.Previous.Length > 3) return BadRequest();
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var candidates = db.LearningQuests.Where(q => q.HoldId == holdId && q.ProjectRequirement == null);
            var selected = candidates.Where(q => q.GameDesignSlot != null);
            var previous = await selected.OrderBy(q => q.GameDesignSlot).Select(q => q.Id).ToArrayAsync(ct);
            if (previous.SequenceEqual(request.Selected)) return NoContent();
            if (!previous.SequenceEqual(request.Previous)) return Conflict();
            if (await candidates.CountAsync(q => request.Selected.Contains(q.Id), ct) != 3) return BadRequest();
            await selected.ExecuteUpdateAsync(s => s.SetProperty(q => q.GameDesignSlot, (int?)null), ct);
            for (var i = 0; i < request.Selected.Length; i++)
            {
                var id = request.Selected[i];
                await candidates.Where(q => q.Id == id).ExecuteUpdateAsync(s => s.SetProperty(q => q.GameDesignSlot, i + 1), ct);
            }
            await tx.CommitAsync(ct);
            return NoContent();
        }
        catch (PostgresException ex) when (ex.SqlState is "40001" or "23505" or "40P01") { return Conflict(); }
    }
}
