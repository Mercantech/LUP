using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

public sealed partial class CtfEventsController
{
    private IQueryable<CtfEventMember> Active(Guid id) =>
        db.CtfEventMembers.Where(m => m.EventId == id && m.LeftAtUtc == null);

    private IQueryable<LearningGroup> ImportableGroups() =>
        from g in db.LearningGroups.AsNoTracking()
        join hold in access.AccessibleHolds(User, manageOnly: true) on g.HoldId equals hold.Id
        where !hold.Archived && (g.GroupSetId == null ||
            db.LearningGroupSets.Any(s => s.Id == g.GroupSetId && s.HoldId == g.HoldId && !s.Archived))
        select g;

    [HttpGet("{id:guid}/groups")]
    public async Task<IActionResult> Groups(Guid id, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        var item = await db.CtfEvents.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, ct);
        if (item == null || !Manages(item, sub) || item.Formation != "groups" || Now >= item.EndsAtUtc) return NotFound();
        var members = await (
            from g in ImportableGroups()
            join hold in db.Hold on g.HoldId equals hold.Id
            from entry in g.Members
            where entry.Membership.HoldId == hold.Id
            orderby hold.Name, g.Name, entry.Membership.DisplayName
            select new { g.Id, Hold = hold.Name, g.Name, entry.MembershipId, entry.Membership.DisplayName,
                entry.Membership.UserSub }).ToArrayAsync(ct);
        var assigned = (await Active(id).Where(m => m.TeamId != null).Select(m => m.UserSub).ToListAsync(ct)).ToHashSet();
        return Ok(members.GroupBy(m => new { m.Id, m.Hold, m.Name }).Select(g => new CtfEventGroup(g.Key.Id,
            g.Key.Hold, g.Key.Name, g.Select(m => new CtfEventGroupMember(m.MembershipId, m.DisplayName ?? "Elev",
                m.UserSub != null, m.UserSub is Guid user && assigned.Contains(user))).ToArray())).ToArray());
    }

    [HttpPost("{id:guid}/join")]
    public async Task<IActionResult> Join(Guid id, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var item = await LockEvent(id, ct);
        if (item == null) return NotFound();
        if (Now >= item.EndsAtUtc) return Closed();
        if (!await HasAlias(sub, ct)) return NeedAlias();
        if (!await Active(id).AnyAsync(m => m.UserSub == sub, ct))
            db.CtfEventMembers.Add(NewMember(id, sub, null, sub, Now));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/leave")]
    public async Task<IActionResult> Leave(Guid id, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var item = await LockEvent(id, ct);
        if (item == null) return NotFound();
        if (Now >= item.StartsAtUtc) return Conflict(new { message = "Tilmeldingen er låst efter start." });
        var current = await Active(id).SingleOrDefaultAsync(m => m.UserSub == sub, ct);
        if (current != null) Close(current, sub, Now);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/teams")]
    public async Task<IActionResult> CreateTeam(Guid id, CtfEventTeamSave request, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var item = await LockEvent(id, ct);
        if (item == null || !item.TeamMode) return NotFound();
        var manage = Manages(item, sub);
        var now = Now;
        if (now >= item.EndsAtUtc) return Closed();
        if (!manage && (now >= item.StartsAtUtc || item.Formation != "self")) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 64 || request.Name.Any(char.IsControl))
            return BadRequest(new { message = "Skriv et teamnavn på 1–64 tegn." });
        var name = request.Name.Trim().Normalize();
        var key = name.ToUpperInvariant();
        if (await db.CtfTeams.AnyAsync(t => t.EventId == id && t.NameKey == key, ct))
            return Conflict(new { message = "Navnet er allerede i brug i konkurrencen." });

        Guid[] users;
        if (request.GroupId is Guid groupId)
        {
            if (!manage || item.Formation != "groups") return Forbid();
            if (request.MembershipIds is not { Length: > 0 } selected || selected.Length > item.MaxTeamSize)
                return BadRequest(new { message = $"Vælg mellem 1 og {item.MaxTeamSize} medlemmer fra gruppen." });
            // Recheck the selected membership records on this request. Never write back to the LUP group.
            users = await (from g in ImportableGroups()
                           where g.Id == groupId
                           from entry in g.Members
                           where selected.Contains(entry.MembershipId) && entry.Membership.HoldId == g.HoldId
                               && entry.Membership.UserSub != null
                           select entry.Membership.UserSub!.Value).Distinct().ToArrayAsync(ct);
            if (users.Length != selected.Length)
                return Conflict(new { message = "Gruppen eller tilknytningen til LUP er ændret. Hent grupperne igen." });
        }
        else if (!manage)
        {
            if (!await HasAlias(sub, ct)) return NeedAlias();
            users = [sub];
        }
        else users = [];

        var teamId = Guid.NewGuid();
        if (users.Length > 0)
        {
            var enrolled = await Active(id).Where(m => users.Contains(m.UserSub)).ToListAsync(ct);
            if (enrolled.Any(m => m.TeamId != null))
                return Conflict(new { message = "En deltager har allerede et team. Flyt deltageren i teamoversigten." });
            foreach (var member in enrolled) Close(member, sub, now);
            await db.SaveChangesAsync(ct);
        }
        db.CtfTeams.Add(new() { Id = teamId, EventId = id, Name = name, NameKey = key, SourceGroupId = request.GroupId });
        foreach (var user in users) db.CtfEventMembers.Add(NewMember(id, user, teamId, sub, now));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(teamId);
    }

    [HttpPost("{id:guid}/assign")]
    public async Task<IActionResult> Assign(Guid id, CtfEventAssignment request, CancellationToken ct)
    {
        if (UserClaims.GetSub(User) is not Guid sub) return Unauthorized();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var item = await LockEvent(id, ct);
        if (item == null || !item.TeamMode) return NotFound();
        var now = Now;
        if (now >= item.EndsAtUtc) return Closed();
        var manage = Manages(item, sub);
        if (!manage && (now >= item.StartsAtUtc || item.Formation != "self" ||
            request.MembershipId != null || request.Alias != null)) return Forbid();

        Guid target;
        CtfEventMember? current;
        if (request.MembershipId is Guid membership)
        {
            current = await Active(id).SingleOrDefaultAsync(m => m.Id == membership, ct);
            if (current == null) return Conflict(new { message = "Deltageren er flyttet. Hent konkurrencen igen." });
            target = current.UserSub;
        }
        else
        {
            target = sub;
            if (request.Alias != null)
            {
                if (string.IsNullOrWhiteSpace(request.Alias) || request.Alias.Length > 48 || request.TeamId == null)
                    return BadRequest(new { message = "Angiv både alias og det ønskede team." });
                var key = request.Alias.Trim().Normalize(System.Text.NormalizationForm.FormKC).ToUpperInvariant();
                var player = await db.CtfProfiles.Where(x => x.AliasKey == key).Select(x => (Guid?)x.UserSub)
                    .SingleOrDefaultAsync(ct);
                if (player == null) return BadRequest(new { message = "Der findes ingen deltager med det alias." });
                target = player.Value;
            }
            else if (!await HasAlias(sub, ct)) return NeedAlias();
            current = await Active(id).SingleOrDefaultAsync(m => m.UserSub == target, ct);
            if (request.Alias != null && current?.TeamId != null)
                return Conflict(new { message = "Deltageren har allerede et team. Brug Flyt i deltagerlisten." });
        }

        if (current?.TeamId == request.TeamId) return NoContent();
        if (request.TeamId is Guid destination)
        {
            if (!await db.CtfTeams.AnyAsync(t => t.EventId == id && t.Id == destination, ct)) return NotFound();
            if (await Active(id).CountAsync(m => m.TeamId == destination, ct) >= item.MaxTeamSize)
                return Conflict(new { message = "Teamet er fyldt. Vælg et andet team." });
        }

        if (current != null)
        {
            Close(current, sub, now);
            await db.SaveChangesAsync(ct);
        }
        db.CtfEventMembers.Add(NewMember(id, target, request.TeamId, sub, now));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        if (current?.TeamId is Guid oldTeam && runner != null)
            await runner.RevokeAsync(oldTeam, target);
        return NoContent();
    }

    private ConflictObjectResult Closed() => Conflict(new { message = "Konkurrencen er afsluttet." });
    private ConflictObjectResult NeedAlias() => Conflict(new { message = "Vælg dit CTF-alias under Profil først." });

    private static CtfEventMember NewMember(Guid id, Guid sub, Guid? teamId, Guid actor, DateTime now) =>
        new() { Id = Guid.NewGuid(), EventId = id, UserSub = sub, TeamId = teamId, JoinedAtUtc = now, JoinedBySub = actor };

    private static void Close(CtfEventMember member, Guid actor, DateTime now)
    {
        member.LeftAtUtc = now;
        member.LeftBySub = actor;
    }
}
