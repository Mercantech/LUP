using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Ctf.Labs;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

[ApiController, Authorize, Route("api/ctf/events")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed partial class CtfEventsController(AppDbContext db, CourseAccess access, TimeProvider clock,
    CtfLabRunner? runner = null) : ControllerBase
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private bool Manages(CtfEvent item, Guid sub) => item.OwnerSub == sub && UserClaims.IsTeacher(User);
    private Task<bool> HasAlias(Guid sub, CancellationToken ct) =>
        db.CtfProfiles.AnyAsync(x => x.UserSub == sub && x.Alias != "", ct);

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var rows = await Summaries(sub).ToArrayAsync(ct);
        return Ok(new CtfEventIndex(Now, await HasAlias(sub, ct), rows));
    }

    private IQueryable<CtfEventSummary> Summaries(Guid sub, Guid? id = null)
    {
        var teacher = UserClaims.IsTeacher(User);
        var active = db.CtfEventMembers.Where(m => m.LeftAtUtc == null);
        var ready = db.CtfReadyTeamIds();
        return from item in db.CtfEvents.AsNoTracking().Where(e => id == null || e.Id == id)
               join membership in active.Where(m => m.UserSub == sub) on item.Id equals membership.EventId into enrolled
               from member in enrolled.DefaultIfEmpty()
               join roster in db.CtfTeams on member.TeamId equals roster.Id into teams
               from team in teams.DefaultIfEmpty()
               orderby item.StartsAtUtc, item.Id
               select new CtfEventSummary(item.Id, item.Title, item.Description, item.StartsAtUtc, item.EndsAtUtc,
                   item.TeamMode, item.Formation, item.MinTeamSize, item.MaxTeamSize, item.Version,
                   teacher && item.OwnerSub == sub, member != null, member == null ? null : member.TeamId,
                   team == null ? null : team.Name, active.Count(m => m.EventId == item.Id),
                   db.CtfTeams.Count(t => t.EventId == item.Id), db.CtfActivities.Count(a => a.EventId == item.Id),
                   member != null && (!item.TeamMode || team != null && ready.Contains(team.Id)));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Detail(Guid id, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var item = await Summaries(sub, id).SingleOrDefaultAsync(ct);
        if (item == null) return NotFound();
        var now = Now;
        var roster = await db.CtfTeams.AsNoTracking().Where(t => t.EventId == id).OrderBy(t => t.Name).ToListAsync(ct);
        var participants = await (
            from member in db.CtfEventMembers.AsNoTracking()
            where member.EventId == id && member.LeftAtUtc == null
            join profile in db.CtfProfiles on member.UserSub equals profile.UserSub into matches
            from profile in matches.DefaultIfEmpty()
            orderby profile.Alias, member.Id
            select new CtfEventParticipant(member.Id, profile == null ? "Afventer alias" : profile.Alias,
                item.CanManage
                    ? (profile == null ? null : profile.RealName) ??
                      db.Memberships.Where(m => m.UserSub == member.UserSub && m.DisplayName != null)
                          .OrderBy(m => m.Id).Select(m => m.DisplayName).FirstOrDefault()
                    : null, member.TeamId)).ToArrayAsync(ct);
        var names = participants.ToLookup(m => m.TeamId, m => m.Alias);
        var ready = roster.Count == 0 ? [] : (await db.CtfReadyTeamIds()
            .Where(x => db.CtfTeams.Any(t => t.EventId == id && t.Id == x)).ToListAsync(ct)).ToHashSet();
        var teams = roster.Select(t => new CtfEventRoster(t.Id, t.Name, names[t.Id].ToArray(), ready.Contains(t.Id))).ToArray();
        // Keep version identifiers, point counters and all management data out of spectator responses.
        var challenges = item.CanManage ? await EventChallenges(id, ct) : [];
        return Ok(new CtfEventDetail(now, await HasAlias(sub, ct), item, teams, item.CanManage ? participants : [], challenges));
    }

    [HttpGet("catalog")]
    public async Task<IActionResult> Catalog(CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is null) return Unauthorized();
        if (!UserClaims.IsTeacher(User)) return Forbid();
        var result = await db.CtfVersions.AsNoTracking()
            .Where(v => v.Approved && !db.CtfActivities.Any(a => a.ChallengeId == v.ChallengeId && a.EventId == null))
            .OrderBy(v => v.Category).ThenBy(v => v.Title)
            .Select(v => new CtfEventChallenge(v.Id, v.ChallengeId, v.Title, v.Category, v.Number, v.StartPoints,
                v.Drop, v.MinPoints, v.FlagCount, v.LabVersionId != null, null, null, false))
            .ToArrayAsync(ct);
        return Ok(result);
    }

    private async Task<CtfEventChallenge[]> EventChallenges(Guid id, CancellationToken ct)
    {
        var versions = await (
            from activity in db.CtfActivities.AsNoTracking()
            where activity.EventId == id
            join v in db.CtfVersions on activity.VersionId equals v.Id
            orderby v.Category, v.Title
            select new { v.Id, v.ChallengeId, v.Title, v.Category, v.Number, v.StartPoints, v.Drop, v.MinPoints,
                v.FlagCount, v.LabVersionId, ActivityId = activity.Id, activity.AwardCount,
                Released = db.CtfActivities.Any(a => a.EventId == null && a.ChallengeId == v.ChallengeId) }).ToArrayAsync(ct);
        return versions.Select(v => new CtfEventChallenge(v.Id, v.ChallengeId, v.Title, v.Category, v.Number,
            v.StartPoints, v.Drop, v.MinPoints, v.FlagCount, v.LabVersionId != null, v.ActivityId,
            NextPoints(v.StartPoints, v.Drop, v.MinPoints, v.AwardCount), v.Released)).ToArray();
    }

    private static int NextPoints(int start, int drop, int minimum, int count) =>
        drop == 0 ? start : (int)Math.Max(minimum, start - (long)drop * count);

    // Score submission, enrollment, roster changes and release share the same competition lock.
    private async Task<CtfEvent?> LockEvent(Guid id, CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT \"Id\" FROM ctf_events WHERE \"Id\" = {id} FOR UPDATE", ct);
        return await db.CtfEvents.SingleOrDefaultAsync(e => e.Id == id, ct);
    }

    private async Task LockChallenges(Guid[] challenges, CancellationToken ct)
    {
        // Serialize scheduling and publication even when two organizers use different versions.
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT \"Id\" FROM ctf_challenges WHERE \"Id\" = ANY ({challenges}) ORDER BY \"Id\" FOR UPDATE", ct);
    }

    [HttpPost]
    public Task<IActionResult> Create(CtfEventSave request, CancellationToken ct) => Save(null, request, ct);

    [HttpPut("{id:guid}")]
    public Task<IActionResult> Update(Guid id, CtfEventSave request, CancellationToken ct) => Save(id, request, ct);

    private async Task<IActionResult> Save(Guid? id, CtfEventSave request, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        if (!UserClaims.IsTeacher(User)) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > 140 || request.Title.Any(char.IsControl)
            || request.Description?.Length > 2000)
            return BadRequest(new { message = "Giv konkurrencen en titel på højst 140 tegn og en kort beskrivelse." });
        if (request.StartsAtUtc.Kind != DateTimeKind.Utc || request.EndsAtUtc.Kind != DateTimeKind.Utc ||
            request.EndsAtUtc <= request.StartsAtUtc || request.EndsAtUtc <= Now)
            return BadRequest(new { message = "Vælg en gyldig start og en senere sluttid i fremtiden." });
        if (request.TeamMode && (request.Formation is not ("teacher" or "self" or "groups") ||
            request.MinTeamSize < 1 || request.MaxTeamSize < request.MinTeamSize || request.MaxTeamSize > 100))
            return BadRequest(new { message = "Vælg, hvordan teams dannes, og angiv en gyldig størrelse fra 1 til 100." });
        if (request.VersionIds is not { Length: > 0 } ids || ids.Distinct().Count() != ids.Length)
            return BadRequest(new { message = "Vælg mindst én godkendt opgave og højst én version af hver." });

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var item = id == null ? new CtfEvent { Id = Guid.NewGuid(), OwnerSub = sub } : await LockEvent(id.Value, ct);
        if (item == null || !Manages(item, sub)) return NotFound();
        if (id != null && (item.StartsAtUtc <= Now || item.Version != request.Version))
            return Conflict(new { message = "Konkurrencen er ændret eller allerede startet. Hent den igen." });
        if (id != null && (item.TeamMode != request.TeamMode || item.Formation != request.Formation && item.TeamMode) &&
            (await db.CtfEventMembers.AnyAsync(m => m.EventId == id && m.LeftAtUtc == null, ct) ||
             await db.CtfTeams.AnyAsync(t => t.EventId == id, ct)))
            return Conflict(new { message = "Deltagerformen er låst, når konkurrencen har deltagere eller teams." });
        if (id != null && request.TeamMode && await db.CtfEventMembers
            .Where(m => m.EventId == id && m.TeamId != null && m.LeftAtUtc == null).GroupBy(m => m.TeamId)
            .AnyAsync(g => g.Count() > request.MaxTeamSize, ct))
            return Conflict(new { message = "Et eksisterende team er større end dit nye maksimum." });

        var selected = await db.CtfVersions.Where(v => ids.Contains(v.Id)).Select(v => new { v.Id, v.ChallengeId }).ToArrayAsync(ct);
        var challengeIds = selected.Select(v => v.ChallengeId).Distinct().ToArray();
        if (challengeIds.Length != ids.Length) return BadRequest(new { message = "Vælg én gyldig version pr. opgave." });
        await LockChallenges(challengeIds, ct);
        var existing = await db.CtfActivities.Where(a => a.EventId == item.Id).ToListAsync(ct);
        var retained = existing.Select(a => a.VersionId).ToArray();
        if (await db.CtfVersions.AnyAsync(v => ids.Contains(v.Id) && !v.Approved && !retained.Contains(v.Id), ct) ||
            await db.CtfActivities.AnyAsync(a => a.EventId == null && challengeIds.Contains(a.ChallengeId), ct))
            return Conflict(new { message = "En opgave er ikke længere godkendt eller er allerede i træningsbanken." });

        if (id == null) db.CtfEvents.Add(item);
        item.Title = request.Title.Trim();
        item.Description = request.Description?.Trim() ?? "";
        item.TeamMode = request.TeamMode;
        item.Formation = item.TeamMode ? request.Formation : "self";
        item.MinTeamSize = item.TeamMode ? request.MinTeamSize : 1;
        item.MaxTeamSize = item.TeamMode ? request.MaxTeamSize : 1;
        item.StartsAtUtc = request.StartsAtUtc;
        item.EndsAtUtc = request.EndsAtUtc;
        item.Version++;
        db.CtfActivities.RemoveRange(existing.Where(a => !challengeIds.Contains(a.ChallengeId)));
        foreach (var selection in selected)
        {
            var activity = existing.SingleOrDefault(a => a.ChallengeId == selection.ChallengeId);
            if (activity == null)
                db.CtfActivities.Add(new() { Id = Guid.NewGuid(), EventId = item.Id, VersionId = selection.Id,
                    ChallengeId = selection.ChallengeId });
            else activity.VersionId = selection.Id;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(item.Id);
    }

    [HttpPost("{id:guid}/release")]
    public async Task<IActionResult> Release(Guid id, CtfEventRelease request, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        if (!UserClaims.IsTeacher(User)) return Forbid();
        if (request.ActivityIds is not { Length: > 0 } ids)
            return BadRequest(new { message = "Markér mindst én opgave til træning." });

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var item = await LockEvent(id, ct);
        if (item == null || !Manages(item, sub)) return NotFound();
        if (Now < item.EndsAtUtc) return Conflict(new { message = "Vent til konkurrencen er afsluttet." });
        var tasks = await EventChallenges(id, ct);
        var selected = tasks.Where(a => a.ActivityId != null && ids.Contains(a.ActivityId.Value)).ToArray();
        if (selected.Length != ids.Length) return BadRequest(new { message = "Kontrollér de valgte opgaver." });
        var challengeIds = selected.Select(a => a.ChallengeId).ToArray();
        await LockChallenges(challengeIds, ct);
        if (await (from a in db.CtfActivities
                   join e in db.CtfEvents on a.EventId equals e.Id
                   where challengeIds.Contains(a.ChallengeId) && e.EndsAtUtc > Now
                   select a.Id).AnyAsync(ct))
            return Conflict(new { message = "En valgt opgave indgår stadig i en anden planlagt eller igangværende konkurrence." });
        if (await db.CtfActivities.AnyAsync(a => a.EventId == null && challengeIds.Contains(a.ChallengeId), ct))
            return Conflict(new { message = "En af opgaverne er allerede frigivet. Hent oversigten igen." });
        foreach (var task in selected)
            db.CtfActivities.Add(new() { Id = Guid.NewGuid(), EventId = null, ChallengeId = task.ChallengeId,
                VersionId = task.VersionId, FrozenPoints = task.CurrentPoints, SourceActivityId = task.ActivityId,
                ReleasedAtUtc = Now });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }
}
