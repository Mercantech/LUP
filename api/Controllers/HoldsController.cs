using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Mercantec.Tech.Api.Controllers;

[ApiController]
[Route("api/holds")]
[Authorize]
public class HoldsController(AppDbContext db, MaalpindeClient? goals = null) : ControllerBase
{
    private readonly CourseAccess access = new(db);

    [HttpGet("mine"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Mine([FromQuery] Guid? asUser, CancellationToken ct,
        [FromQuery] bool includeArchived = false)
    {
        if (UserClaims.GetSub(User) is not Guid subject || subject == Guid.Empty)
            return Unauthorized();

        var teacher = UserClaims.IsTeacher(User);
        if (asUser.HasValue && !teacher)
            return Forbid();
        if (asUser == Guid.Empty)
            return BadRequest(new { error = "invalid_user" });

        var canManage = teacher && !asUser.HasValue;
        var holds = access.AccessibleHolds(User, manageOnly: teacher).AsNoTracking();
        if (!includeArchived)
            holds = holds.Where(h => !h.Archived);
        if (asUser is Guid pupil)
            holds = holds.Where(h => h.Memberships.Any(member => member.UserSub == pupil));

        var cards = await holds.OrderBy(h => h.Name).ThenBy(h => h.Id)
            .Select(h => new
            {
                h.Id,
                h.ForloebId,
                HoldName = h.Name,
                ForloebName = h.Forloeb.Name,
                h.Forloeb.Description,
                h.CreatedAtUtc,
                h.TemplateSlug,
                h.Archived,
                MemberCount = canManage ? h.Memberships.Count : 0,
                UnlinkedMemberCount = canManage ? h.Memberships.Count(member => member.UserSub == null) : 0,
                PrimaryLectioKey = h.LectioHoldKey,
                Sources = h.LectioSources.OrderBy(source => source.LectioHoldKey)
                    .Select(source => new HoldLectioBadge(source.LectioHoldKey, source.LectioHoldName)).ToArray(),
                IsFavorite = !asUser.HasValue && db.HoldFavorites.Any(f => f.UserSub == subject && f.HoldId == h.Id)
            })
            .ToArrayAsync(ct);

        return Ok(cards.Select(card =>
        {
            var sources = card.Sources;
            if (card.PrimaryLectioKey is { Length: > 0 } primary &&
                !sources.Any(source => string.Equals(source.Key, primary, StringComparison.OrdinalIgnoreCase)))
                sources = [new HoldLectioBadge(primary, null), .. sources];

            return new MyHoldCard(card.Id, card.ForloebId, card.HoldName, card.ForloebName,
                card.Description, card.CreatedAtUtc, card.MemberCount, card.UnlinkedMemberCount,
                sources, canManage, card.IsFavorite, card.TemplateSlug, card.Archived);
        }).ToArray());
    }

    [HttpPatch("{id:guid}/name")]
    public async Task<IActionResult> Rename(Guid id, RenameHold input, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid subject || subject == Guid.Empty)
            return Unauthorized();

        var name = input.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200 || name.Any(char.IsControl))
            return BadRequest(new { error = "invalid_name" });

        var updated = await access.AccessibleHolds(User, manageOnly: true).Where(h => h.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(h => h.Name, name), ct);
        return updated == 0 ? NotFound() : NoContent();
    }

    [HttpPut("{id:guid}/archive")]
    public async Task<IActionResult> SetArchived(Guid id, SetHoldArchived input, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid subject || subject == Guid.Empty)
            return Unauthorized();

        var hold = await access.AccessibleHolds(User, manageOnly: true).SingleOrDefaultAsync(h => h.Id == id, ct);
        if (hold == null) return NotFound();
        hold.Archived = input.Archived;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, [FromBody] ConfirmHoldDeletion input, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid subject || subject == Guid.Empty)
            return Unauthorized();

        var manageable = access.AccessibleHolds(User, manageOnly: true).Where(h => h.Id == id);
        var hold = await manageable.Select(h => new { h.ForloebId, h.Name }).SingleOrDefaultAsync(ct);
        if (hold is null)
            return NotFound();
        if (!string.Equals(hold.Name, input.Name, StringComparison.Ordinal))
            return Conflict(new { error = "hold_name_mismatch" });

        // These records have restrictive hold references, or need an active hold for review.
        var linked = await manageable.AnyAsync(h =>
            db.NotionCollections.Any(c => c.HoldId == h.Id)
            || db.NotionPages.Any(p => p.HoldId == h.Id)
            || db.NotebookDocuments.Any(p => p.HoldId == h.Id)
            || db.DrawingGrants.Any(g => g.HoldId == h.Id)
            || db.FileAssets.Any(f => f.HoldId == h.Id)
            || db.CourseMaterials.Any(m => m.HoldId == h.Id)
            || db.LearningQuests.Any(q => q.HoldId == h.Id)
            || db.LearningGroups.Any(g => g.HoldId == h.Id)
            || db.LearningGroupSets.Any(s => s.HoldId == h.Id)
            || db.AccountBadges.Any(b => b.HoldId == h.Id && b.Status == "pending"), ct);
        if (linked)
            return Conflict(new { error = "hold_in_use" });

        try
        {
            // The one-to-one Forloeb owns the hold. A single delete also removes its cascading dependents.
            var deleted = await db.Forloeb.Where(f => f.Id == hold.ForloebId
                    && manageable.Any(h => h.ForloebId == f.Id && h.Name == input.Name))
                .ExecuteDeleteAsync(ct);
            return deleted == 1 ? NoContent() : Conflict(new { error = "hold_changed" });
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return Conflict(new { error = "hold_in_use" });
        }
    }

    [HttpPut("{id:guid}/template")]
    public async Task<IActionResult> SetTemplate(Guid id, UpdateHoldTemplate input, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid subject || subject == Guid.Empty)
            return Unauthorized();

        var hold = access.AccessibleHolds(User, manageOnly: true).Where(h => h.Id == id);
        if (!await hold.AnyAsync(ct))
            return NotFound();

        var template = HoldTemplateSetup.Find(input.TemplateSlug);
        if (input.TemplateSlug is not null && template is null)
            return BadRequest(new { error = "invalid_hold_template" });

        List<HoldLearningGoal>? imported = null;
        if (template is not null)
        {
            imported = await HoldTemplateSetup.LoadGoalsAsync(id, template, goals, ct);
            if (imported is null)
                return StatusCode(503, new { error = "hold_template_goals_unavailable" });
        }

        // Updating the hold first serializes template changes and draft creation for this hold.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await hold.ExecuteUpdateAsync(setters => setters.SetProperty(h => h.TemplateSlug, template == null ? null : template.Slug), ct) != 1)
            return NotFound();

        var addedGoals = 0;
        var createdDraft = false;
        if (template is not null && imported is not null)
        {
            foreach (var goal in imported.OrderBy(g => g.SubjectCode, StringComparer.Ordinal).ThenBy(g => g.Number))
                addedGoals += await HoldTemplateSetup.InsertGoalAsync(db, goal, ct);

            createdDraft = !await db.TeachingCourses.AnyAsync(course => course.HoldId == id, ct);
            if (createdDraft)
            {
                HoldTemplateSetup.StageDraft(db, id, template);
                await db.SaveChangesAsync(ct);
            }
        }

        await tx.CommitAsync(ct);
        return Ok(new HoldTemplateUpdateResult(addedGoals, createdDraft));
    }

    [HttpPut("{id:guid}/favorite")]
    public async Task<IActionResult> AddFavorite(Guid id, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid subject || subject == Guid.Empty)
            return Unauthorized();
        if (!await access.CanAccessAsync(id, User, ct))
            return NotFound();

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO hold_favorites (\"UserSub\", \"HoldId\") VALUES ({subject}, {id}) ON CONFLICT (\"UserSub\", \"HoldId\") DO NOTHING", ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}/favorite")]
    public async Task<IActionResult> RemoveFavorite(Guid id, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid subject || subject == Guid.Empty)
            return Unauthorized();
        if (!await access.CanAccessAsync(id, User, ct))
            return NotFound();

        await db.HoldFavorites.Where(f => f.UserSub == subject && f.HoldId == id).ExecuteDeleteAsync(ct);
        return NoContent();
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<object>> Get(Guid id, CancellationToken ct)
    {
        var hold = await db.Hold
            .AsNoTracking()
            .Include(h => h.Forloeb)
            .Include(h => h.Memberships)
            .FirstOrDefaultAsync(h => h.Id == id, ct);

        if (hold is null)
            return NotFound();

        return Ok(new
        {
            hold.Id,
            hold.Name,
            hold.ForloebId,
            forloebName = hold.Forloeb.Name,
            hold.LectioHoldKey,
            hold.CreatedAtUtc,
            memberCount = hold.Memberships.Count,
            shadowCount = hold.Memberships.Count(m => m.UserSub == null)
        });
    }

    [HttpGet("{id:guid}/memberships")]
    public async Task<ActionResult<IEnumerable<object>>> ListMemberships(Guid id, CancellationToken ct)
    {
        var exists = await db.Hold.AnyAsync(h => h.Id == id, ct);
        if (!exists)
            return NotFound();

        var items = await db.Memberships
            .AsNoTracking()
            .Where(m => m.HoldId == id)
            .OrderBy(m => m.DisplayName ?? m.LectioId ?? "")
            .Select(m => new
            {
                m.Id,
                m.HoldId,
                m.UserSub,
                m.LectioId,
                m.DisplayName,
                m.Source,
                isShadow = m.UserSub == null,
                m.CreatedAtUtc
            })
            .ToListAsync(ct);

        return Ok(items);
    }

    public sealed record AddMembershipRequest(Guid? UserSub, string? LectioId, string? DisplayName, string? Source);

    /// <summary>Manuel tilføjelse af elev (claimed eller shadow). Underviser/Admin.</summary>
    [HttpPost("{id:guid}/memberships")]
    public async Task<ActionResult<object>> AddMembership(Guid id, [FromBody] AddMembershipRequest body, CancellationToken ct)
    {
        if (!UserClaims.IsTeacher(User))
            return Forbid();

        var source = string.IsNullOrWhiteSpace(body.Source) ? "manual" : body.Source.Trim().ToLowerInvariant();
        if (source is not ("manual" or "lectio"))
            return BadRequest(new { error = "invalid_source" });

        var userSub = body.UserSub is Guid g && g != Guid.Empty ? g : (Guid?)null;
        var lectioId = string.IsNullOrWhiteSpace(body.LectioId) ? null : body.LectioId.Trim();
        if (userSub is null && lectioId is null)
            return BadRequest(new { error = "need_user_sub_or_lectio_id" });
        if (lectioId is { Length: > 64 } || body.DisplayName?.Trim().Length > 200)
            return BadRequest(new { error = "invalid_member_fields" });

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await access.AccessibleHolds(User, manageOnly: true).Where(h => h.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(h => h.Name, h => h.Name), ct) != 1)
            return NotFound();

        if (userSub is not null)
        {
            var exists = await db.Memberships.AnyAsync(m => m.HoldId == id && m.UserSub == userSub, ct);
            if (exists)
                return Conflict(new { error = "already_member" });
        }

        if (lectioId is not null)
        {
            var key = lectioId.ToLowerInvariant();
            var exists = await db.Memberships.AnyAsync(m => m.HoldId == id && m.LectioId != null && m.LectioId.ToLower() == key, ct);
            if (exists)
                return Conflict(new { error = "already_member_lectio" });
        }

        var membership = new Membership
        {
            Id = Guid.NewGuid(),
            HoldId = id,
            UserSub = userSub,
            LectioId = lectioId,
            DisplayName = string.IsNullOrWhiteSpace(body.DisplayName) ? null : body.DisplayName.Trim(),
            Source = source,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        db.Memberships.Add(membership);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (IsDuplicateMembership(ex))
        {
            return Conflict(new { error = "already_member" });
        }
        await tx.CommitAsync(ct);

        return Created($"/api/holds/{id}/memberships", new
        {
            membership.Id,
            membership.HoldId,
            membership.UserSub,
            membership.LectioId,
            membership.DisplayName,
            membership.Source,
            isShadow = membership.IsShadow,
            membership.CreatedAtUtc
        });
    }

    internal static bool IsDuplicateMembership(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_memberships_HoldId_UserSub" or "IX_memberships_HoldId_LectioId" }
        || ex.InnerException?.Message.Contains("UNIQUE constraint failed: memberships.HoldId,", StringComparison.Ordinal) == true;
}
