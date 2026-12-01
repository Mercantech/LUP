using System.Text.Json;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/holds/{holdId:guid}/learning-goals")]
public sealed class HoldLearningGoalsController(AppDbContext db, CourseAccess access, MaalpindeClient source) : ControllerBase
{
    [HttpGet("catalog")]
    public async Task<IActionResult> Catalog(Guid holdId, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        return await ReadCatalog(ct) is { } catalog ? Ok(catalog) : StatusCode(503);
    }

    [HttpPost]
    public async Task<IActionResult> Import(Guid holdId, ImportGoals request, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        if (request.Numbers is not { Length: > 0 and <= 500 }) return BadRequest();
        var catalog = await ReadCatalog(ct);
        if (catalog is null) return StatusCode(503);
        if (catalog.RegelgrundlagsId != request.RegelgrundlagsId) return Conflict();
        var subject = catalog.Fag.FirstOrDefault(f => f.Kode == request.SubjectCode);
        if (subject is null) return BadRequest();
        var numbers = request.Numbers.ToHashSet();
        var goals = subject.Maalpinde.Where(p => numbers.Contains(p.Nummer)).ToArray();
        if (numbers.Count != goals.Length) return BadRequest();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        foreach (var goal in goals.OrderBy(g => g.Nummer))
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO hold_learning_goals ("HoldId", "SourceVersion", "EffectiveDate", "SubjectCode", "SubjectName", "Number", "Text")
                VALUES ({holdId}, {catalog.RegelgrundlagsId}, {catalog.IkraftTraedelsesdato}, {subject.Kode}, {subject.Betegnelse}, {goal.Nummer}, {goal.Tekst})
                ON CONFLICT ("HoldId", "SourceVersion", "SubjectCode", "Number") DO NOTHING
                """, ct);
        }
        await tx.CommitAsync(ct);
        return NoContent();
    }

    [HttpDelete("{version:int}/{code}/{number:int}")]
    public async Task<IActionResult> Remove(Guid holdId, int version, string code, int number, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        await db.HoldLearningGoals.Where(g => g.HoldId == holdId && g.SourceVersion == version && g.SubjectCode == code && g.Number == number)
            .ExecuteDeleteAsync(ct);
        return NoContent();
    }

    private async Task<MaalpindeCatalog?> ReadCatalog(CancellationToken ct)
    {
        try { return await source.GetAsync(ct); }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException
            || ex is OperationCanceledException && !ct.IsCancellationRequested) { return null; }
    }
}
