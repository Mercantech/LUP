using System.Text.Json;
using Mercantec.Tech.Api.Classroom;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/holds/{holdId:guid}/classroom/rosters")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ClassroomRostersController(AppDbContext db, CourseAccess access) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(Guid holdId, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        return Ok(await db.ClassroomRosters.AsNoTracking().Where(r => r.HoldId == holdId).OrderBy(r => r.Name).ThenBy(r => r.Id)
            .Select(r => new ClassroomRosterSummary(r.Id, r.Name, r.MemberCount)).ToArrayAsync(ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid holdId, Guid id, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        var row = await db.ClassroomRosters.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id && r.HoldId == holdId, ct);
        return row is null ? NotFound() : Ok(Detail(row));
    }

    [HttpPost]
    public Task<IActionResult> Create(Guid holdId, SaveClassroomRoster body, CancellationToken ct) => Save(holdId, null, body, ct);

    [HttpPut("{id:guid}")]
    public Task<IActionResult> Update(Guid holdId, Guid id, SaveClassroomRoster body, CancellationToken ct) => Save(holdId, id, body, ct);

    private async Task<IActionResult> Save(Guid holdId, Guid? id, SaveClassroomRoster body, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        if (string.IsNullOrWhiteSpace(body.Name) || body.Name.Trim().Length > 120 || body.Name.Any(char.IsControl))
            return BadRequest(new { error = "Giv listen et navn på højst 120 tegn." });
        ClassroomRosterMember[] members;
        try { members = ClassroomRosterRules.Parse(body.Csv); }
        catch (FormatException ex) { return BadRequest(new { error = ex.Message }); }

        var row = id.HasValue ? await db.ClassroomRosters.SingleOrDefaultAsync(r => r.Id == id && r.HoldId == holdId, ct)
            : new ClassroomRoster { Id = Guid.NewGuid(), HoldId = holdId };
        if (row is null) return NotFound();
        if (row.Version != body.Version) return Changed();
        row.Name = body.Name.Trim();
        row.MembersJson = JsonSerializer.Serialize(members);
        row.MemberCount = members.Length;
        row.Version++;
        if (!id.HasValue) db.ClassroomRosters.Add(row);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Changed(); }
        return Ok(Detail(row));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid holdId, Guid id, [FromQuery] int version, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        var row = await db.ClassroomRosters.SingleOrDefaultAsync(r => r.HoldId == holdId && r.Id == id, ct);
        if (row is null) return NotFound();
        if (row.Version != version) return Changed();
        if (await db.ClassroomAssignments.AnyAsync(a => a.RosterId == id, ct)) return InUse();
        db.ClassroomRosters.Remove(row);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Changed(); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            return InUse();
        }
        return NoContent();
    }

    private ConflictObjectResult Changed() => Conflict(new { error = "Listen er ændret. Hent den igen før du gemmer." });
    private ConflictObjectResult InUse() => Conflict(new { error = "Listen bruges på en GitHub-opgave. Skift deltagerlisten på opgaven først." });
    private static ClassroomRosterDetail Detail(ClassroomRoster row) =>
        new(row.Id, row.Name, ClassroomRosterRules.Read(row.MembersJson), row.Version);
}
