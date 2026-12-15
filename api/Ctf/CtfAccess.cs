using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Ctf;

public sealed record CtfPlayContext(CtfActivity Activity, CtfVersion Version, Guid OwnerId, Guid? TeamId,
    DateTime? EndsAtUtc, string? TeamName, DateTime? StartsAtUtc);

public static class CtfAccess
{
    public static bool IsManager(IConfiguration config, Guid sub) =>
        (config["Ctf:ManagerSubs"] ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries)
            .Any(s => Guid.TryParse(s.Trim(), out var id) && id != Guid.Empty && id == sub);

    internal static async Task<(Guid? TeamId, string? Name)?> MembershipAsync(AppDbContext db, CtfEvent game,
        Guid sub, CancellationToken ct)
    {
        var member = await db.CtfEventMembers.AsNoTracking().SingleOrDefaultAsync(
            m => m.EventId == game.Id && m.UserSub == sub && m.LeftAtUtc == null, ct);
        if (member == null) return null;
        if (!game.TeamMode) return (null, null);
        if (member.TeamId is not Guid team) return null;
        if (!await db.CtfReadyTeamIds().ContainsAsync(team, ct)) return null;
        var name = await db.CtfTeams.Where(t => t.Id == team && t.EventId == game.Id).Select(t => t.Name)
            .SingleOrDefaultAsync(ct);
        return name is null ? null : (team, name);
    }

    public static async Task<CtfPlayContext?> OpenAsync(AppDbContext db, Guid sub, Guid activityId, CancellationToken ct,
        DateTime? receivedAtUtc = null)
    {
        var row = await (from a in db.CtfActivities
                         join v in db.CtfVersions on a.VersionId equals v.Id
                         where a.Id == activityId && v.ChallengeId == a.ChallengeId
                         select new { Activity = a, Version = v }).AsTracking().SingleOrDefaultAsync(ct);
        if (row == null || !await db.CtfProfiles.AnyAsync(p => p.UserSub == sub, ct)) return null;
        if (row.Activity.EventId is not Guid eventId)
            return row.Activity.FrozenPoints is null ? null : new(row.Activity, row.Version, sub, null, null, null, null);
        var game = await db.CtfEvents.AsNoTracking().SingleOrDefaultAsync(e => e.Id == eventId, ct);
        var now = receivedAtUtc ?? DateTime.UtcNow;
        if (game == null || now < game.StartsAtUtc || now >= game.EndsAtUtc) return null;
        if (await MembershipAsync(db, game, sub, ct) is not { } member) return null;
        return new(row.Activity, row.Version, member.TeamId ?? sub, member.TeamId, game.EndsAtUtc, member.Name, game.StartsAtUtc);
    }

    public static async Task<bool> CanReadVersionAsync(AppDbContext db, Guid sub, Guid versionId, CancellationToken ct,
        Guid? ownerId = null)
    {
        var now = DateTime.UtcNow;
        var ids = await db.CtfActivities.Where(a => a.VersionId == versionId && (a.EventId == null ||
            db.CtfEvents.Any(e => e.Id == a.EventId && e.StartsAtUtc <= now && now < e.EndsAtUtc)))
            .Select(a => a.Id).ToArrayAsync(ct);
        foreach (var id in ids)
            if (await OpenAsync(db, sub, id, ct) is { } play && (ownerId == null || play.OwnerId == ownerId))
                return true;
        return false;
    }

    internal static async Task<string?> ExclusionAsync(AppDbContext db, CtfPlayContext play, CancellationToken ct)
    {
        var key = play.Activity.ChallengeId;
        var author = play.Version.AuthorSub;
        var readers = db.CtfExclusions.Where(x => x.ChallengeId == key).Select(x => x.UserSub);
        if (play.TeamId is Guid team)
        {
            // A transfer during the contest must not clear the old team's disqualification.
            var start = play.StartsAtUtc!.Value;
            return await db.CtfEventMembers.AnyAsync(m => m.EventId == play.Activity.EventId && m.TeamId == team
                && (m.LeftAtUtc == null || m.LeftAtUtc > start)
                && (m.UserSub == author || readers.Contains(m.UserSub)), ct)
                ? "Teamet kan løse opgaven uden point, fordi et nuværende eller tidligere medlem har haft adgang til facit." : null;
        }
        if (play.OwnerId == author || await readers.ContainsAsync(play.OwnerId, ct))
            return "Du kan løse opgaven uden point, fordi du har haft adgang til facit.";
        if (play.Activity.EventId is null && await db.CtfProgress.AnyAsync(
            p => p.Personal && p.OwnerId == play.OwnerId && p.ChallengeId == key, ct))
            return "Du har allerede fået personlige point for denne opgave.";
        return null;
    }
}
