using System.Text;
using System.Text.RegularExpressions;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Ctf;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/ctf")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CtfController(AppDbContext db, CourseAccess courses, IConfiguration config,
    IDataProtectionProvider protection) : ControllerBase
{
    [HttpGet("me")]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var profile = await db.CtfProfiles.AsNoTracking().SingleOrDefaultAsync(x => x.UserSub == sub, ct);
        var holds = await courses.AccessibleHolds(User).OrderBy(h => h.Name).Select(h => new CtfHoldChoice(h.Id, h.Name))
            .ToArrayAsync(ct);
        var scores = await db.CtfProgress.Where(p => p.OwnerId == sub && p.Personal).GroupBy(p => p.OwnerId)
            .Select(g => new { Points = g.Sum(p => (long)p.Points), Solved = g.Count() }).SingleOrDefaultAsync(ct);
        return Ok(new CtfMe(profile?.Alias, profile?.Hidden ?? false, UserClaims.IsTeacher(User),
            CtfAccess.IsManager(config, sub), scores?.Points ?? 0, scores?.Solved ?? 0,
            await db.CtfActivities.CountAsync(a => a.EventId == null, ct), holds,
            await CtfStandings.MyTeamsAsync(db, sub, ct)));
    }

    [HttpPut("me"), RequestSizeLimit(2048)]
    public async Task<IActionResult> UpdateMe(CtfProfileInput input, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var alias = input.Alias?.Trim().Normalize(NormalizationForm.FormKC) ?? "";
        if (!Regex.IsMatch(alias, @"\A[\p{L}\p{Nd}][\p{L}\p{Nd}_-]{1,23}\z"))
            return BadRequest(new { error = "Vælg 2–24 bogstaver, tal, bindestreger eller understregninger. Start med et bogstav eller tal." });
        var key = alias.ToUpperInvariant();
        var p = await db.CtfProfiles.SingleOrDefaultAsync(x => x.UserSub == sub, ct);
        if (p == null) db.CtfProfiles.Add(p = new() { UserSub = sub });
        p.Alias = alias;
        p.AliasKey = key;
        p.Hidden = input.Hidden;
        p.RealName = UserClaims.EditorName(User)
            ?? await db.Memberships.Where(m => m.UserSub == sub && m.DisplayName != null)
                .Select(m => m.DisplayName).FirstOrDefaultAsync(ct)
            ?? await db.ProfileNames.Where(x => x.UserSub == sub).Select(x => x.DisplayName).FirstOrDefaultAsync(ct)
            ?? "Navn ikke registreret";
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException e) when (e.InnerException is Npgsql.PostgresException { SqlState: "23505" }
                                        || IsAliasConflict(e))
        {
            return Conflict(new { error = "Aliaset er allerede i brug. Vælg et andet." });
        }
        return await Me(ct);
        static bool IsAliasConflict(DbUpdateException e) =>
            e.InnerException?.Message.Contains("UNIQUE constraint failed: ctf_profiles", StringComparison.Ordinal) == true;
    }

    [HttpGet("identities")]
    public async Task<IActionResult> Identities([FromQuery] string? search, CancellationToken ct)
    {
        if (!UserClaims.IsTeacher(User)) return Forbid();
        var term = search?.Trim().Normalize(NormalizationForm.FormKC).ToUpperInvariant() ?? "";
        return Ok(await db.CtfProfiles.Where(x => x.AliasKey.Contains(term)).OrderBy(x => x.Alias).Take(100)
            .Select(x => new CtfIdentity(x.Alias, x.RealName)).ToArrayAsync(ct));
    }

    [HttpGet("standings")]
    public async Task<IActionResult> Standings([FromQuery] Guid? holdId, [FromQuery] string? period, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        if (period is not (null or "week" or "month" or "year" or "all")) return BadRequest();
        if (holdId is Guid hold && !await courses.CanAccessAsync(hold, User, ct)) return Forbid();
        return Ok(await CtfStandings.PersonalAsync(db, sub, holdId, period ?? "all", ct));
    }

    [HttpGet("events/{id:guid}/standings")]
    public async Task<IActionResult> EventStandings(Guid id, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var board = await CtfStandings.EventAsync(db, sub, id, ct);
        return board == null ? NotFound() : Ok(board);
    }

    [HttpGet("activities")]
    public async Task<IActionResult> List([FromQuery] Guid? eventId, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        string? teamName = null;
        Guid owner = sub;
        CtfEvent? game = null;
        if (eventId != null)
        {
            game = await db.CtfEvents.AsNoTracking().SingleOrDefaultAsync(e => e.Id == eventId, ct);
            if (game == null) return NotFound();
            var now = DateTime.UtcNow;
            if (now < game.StartsAtUtc || now >= game.EndsAtUtc)
                return Conflict(new { error = "Konkurrencen er ikke åben for besvarelser." });
            if (await CtfAccess.MembershipAsync(db, game, sub, ct) is not { } member)
                return Conflict(new { error = "Tjek din tilmelding og teamstørrelse under Konkurrencer." });
            teamName = member.Name;
            owner = member.TeamId ?? sub;
        }
        var rows = await (from a in db.CtfActivities.AsNoTracking()
                          join v in db.CtfVersions.AsNoTracking() on a.VersionId equals v.Id
                          join progress in db.CtfProgress.AsNoTracking().Where(p => p.OwnerId == owner)
                              on a.Id equals progress.ActivityId into progressRows
                          from p in progressRows.DefaultIfEmpty()
                          where a.EventId == eventId && (a.EventId != null || a.FrozenPoints != null)
                          orderby v.Category, v.Title, a.Id
                          select new { a, v, p }).ToListAsync(ct);
        return Ok(new CtfTaskList(game?.Title ?? "Træningsbank", teamName, game?.EndsAtUtc,
            rows.Select(r => CtfScoring.Row(r.a, r.v, r.p)).ToArray()));
    }

    [HttpGet("activities/{id:guid}")]
    public async Task<IActionResult> Detail(Guid id, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var play = await CtfAccess.OpenAsync(db, sub, id, ct);
        if (play == null) return NotFound(new { error = "Kontrollér dit alias, din tilmelding og opgavens åbningstid." });
        var v = play.Version;
        var p = await db.CtfProgress.AsNoTracking().SingleOrDefaultAsync(x => x.ActivityId == id && x.OwnerId == play.OwnerId, ct);
        var content = CtfWorkshopContent.Render(v, play.OwnerId);
        CtfWorkshopContent.BindBrowser(HttpContext, sub, protection);
        return Ok(new CtfTaskDetail(CtfScoring.Row(play.Activity, v, p), play.Activity.EventId, play.TeamName, play.EndsAtUtc,
            content.Description, content.Code, v.Hint, v.Link, p?.CompletedAtUtc != null ? null :
                await CtfAccess.ExclusionAsync(db, play, ct),
            await CtfWorkshopContent.Materials(db, v.Id, sub, ct, play.OwnerId, protection)));
    }

    [HttpPost("activities/{id:guid}/flags"), EnableRateLimiting("ctf-answers"), RequestSizeLimit(4096)]
    public async Task<IActionResult> Answer(Guid id, CtfAnswer input, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        if (string.IsNullOrWhiteSpace(input.Flag) || input.Flag.Length > 1024)
            return BadRequest(new { error = "Skriv et flag på op til 1.024 tegn." });
        var result = await CtfScoring.SubmitAsync(db, sub, id, input.Flag, ct);
        return result == null ? NotFound(new { error = "Opgaven er lukket, eller din adgang er ændret." }) : Ok(result);
    }
}
