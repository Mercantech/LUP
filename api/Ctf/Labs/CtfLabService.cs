using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Ctf.Labs;

internal sealed record CtfLabAccess(string Kind, Guid ActivityId, Guid OwnerId, Guid? TeamId,
    CtfVersion Version, CtfLabVersion Lab, DateTime? DeadlineUtc);

public sealed partial class CtfLabService(AppDbContext db, CtfLabRunner runner)
{
    internal async Task<CtfLabAccess?> Access(Guid sub, Guid id, bool review, CancellationToken ct)
    {
        CtfVersion? version;
        Guid? teamId = null;
        DateTime? ends = null;
        if (review)
        {
            if (!await CtfWorkshopController.CanTestAsync(db, id, sub, ct)) return null;
            version = await db.CtfVersions.AsNoTracking().SingleAsync(v => v.Id == id, ct);
        }
        else
        {
            var play = await CtfAccess.OpenAsync(db, sub, id, ct);
            if (play == null) return null;
            version = play.Version;
            teamId = play.TeamId;
            ends = play.EndsAtUtc;
        }
        if (version.LabVersionId is not Guid labId || !(version.LabWeb || version.LabTerminal)) return null;
        var lab = await db.CtfLabVersions.AsNoTracking()
            .SingleOrDefaultAsync(v => v.Id == labId && v.State == "approved", ct);
        if (lab == null || !CtfLabRules.ValidDigest(lab.ImageDigest)) return null;
        return new(review ? "review" : ends == null ? "practice" : "event", id, teamId ?? sub, teamId, version, lab, ends);
    }

    private IQueryable<CtfLabSession> Sessions(CtfLabAccess access) =>
        db.CtfLabSessions.Where(s => s.ActivityId == access.ActivityId && s.OwnerId == access.OwnerId
            && s.Kind == access.Kind && s.LabVersionId == access.Lab.Id);

    // All instances use the PostgreSQL settings row when claiming slots or inserting queue entries.
    // No HTTP calls are performed under the global lock.
    private async Task<CtfLabPolicy> PolicyForUpdate(CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlRawAsync("SELECT 1 FROM ctf_lab_settings FOR UPDATE", ct);
        return await db.CtfLabPolicies.AsNoTracking().SingleAsync(ct);
    }

    private async Task<CtfLabSession?> ForUpdate(Guid workspaceId, CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM ctf_lab_sessions WHERE \"Id\" = {workspaceId} FOR UPDATE", ct);
        return await db.CtfLabSessions.SingleOrDefaultAsync(x => x.Id == workspaceId, ct);
    }

    internal async Task<CtfLabStatus> Status(CtfLabAccess access, CancellationToken ct)
    {
        var p = await db.CtfLabPolicies.AsNoTracking().SingleAsync(ct);
        var row = await Sessions(access).AsNoTracking().SingleOrDefaultAsync(ct);
        var now = DateTime.UtcNow;
        var state = row?.State ?? "stopped";
        if (row != null && state == "active" && CtfLabRules.Expired(row, now)) state = "stopping";
        return new(row?.SessionId, state, runner.Configured, access.Version.LabWeb, access.Version.LabTerminal,
            row?.ExpiresUtc, access.DeadlineUtc, row?.SavedUtc, row?.SaveFailed ?? false,
            p.WarningMinutes, p.ExtensionMinutes, p.BackupMinutes, now, access.TeamId != null);
    }

    internal async Task<bool> Enqueue(CtfLabAccess access, Guid sub, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var policy = await PolicyForUpdate(ct);
        var row = await Sessions(access).SingleOrDefaultAsync(ct);
        var now = DateTime.UtcNow;
        if (access.DeadlineUtc <= now) return false;
        if (row is null)
        {
            row = new CtfLabSession
            {
                Kind = access.Kind, ActivityId = access.ActivityId, OwnerId = access.OwnerId, TeamId = access.TeamId,
                LabVersionId = access.Lab.Id, DeadlineUtc = access.DeadlineUtc
            };
            db.CtfLabSessions.Add(row);
        }
        else
        {
            if (row.State != "stopped") return true;
            if (CtfLabRules.DeleteAfter(row, policy) <= now) return false;
            row.SessionId = Guid.NewGuid();
            row.State = "queued";
            row.ExpiresUtc = null;
            row.NextAttemptUtc = null;
        }
        row.RequestedBySub = sub;
        row.RequestedUtc = row.LastActivityUtc = now;
        row.Revision++;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    internal async Task<bool> Change(CtfLabAccess access, Guid sessionId, string action, DateTime? expectedExpiry, CancellationToken ct)
    {
        var key = await Sessions(access).Where(x => x.SessionId == sessionId).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        if (key == null) return false;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var row = await ForUpdate(key.Value, ct);
        var now = DateTime.UtcNow;
        if (row == null || row.SessionId != sessionId || CtfLabRules.Expired(row, now) || row.State != "active") return false;
        var policy = await db.CtfLabPolicies.AsNoTracking().SingleAsync(ct);
        if (action == "extend")
        {
            if (row.ExpiresUtc is not DateTime expiry || expectedExpiry != expiry) return false;
            row.ExpiresUtc = CtfLabRules.Limit(expiry.AddMinutes(policy.ExtensionMinutes), row.DeadlineUtc);
            if (row.ExpiresUtc == expiry) return false;
        }
        var remote = await runner.Action(row, action, policy, ct);
        if (remote.State != "ready") return false;
        var previous = row.SavedUtc;
        ApplyRemote(row, remote, now);
        row.LastActivityUtc = now;
        if (action == "save" && (row.SavedUtc == previous || remote.BackupFailed)) row.SaveFailed = true;
        row.Revision++;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    internal async Task<bool> CheckConnection(Guid sessionId, Guid viewer, string tool, CancellationToken ct)
    {
        var row = await db.CtfLabSessions.AsNoTracking().SingleOrDefaultAsync(s => s.SessionId == sessionId, ct);
        if (row == null) return false;
        if (tool == "files")
            return await CanDownload(viewer, row.Id, ct) != null;
        if (row.State != "active" || CtfLabRules.Expired(row, DateTime.UtcNow)) return false;
        var access = await Access(viewer, row.ActivityId, row.Kind == "review", ct);
        return access != null && row.Kind == access.Kind && row.OwnerId == access.OwnerId
            && row.LabVersionId == access.Lab.Id && (tool == "web" && access.Version.LabWeb
                || tool == "terminal" && access.Version.LabTerminal);
    }

    internal async Task<CtfLabLink?> Ticket(Guid sessionId, Guid viewer, string tool, CancellationToken ct)
    {
        if (!await CheckConnection(sessionId, viewer, tool, ct)) return null;
        var row = await db.CtfLabSessions.AsNoTracking().SingleOrDefaultAsync(s => s.SessionId == sessionId, ct);
        return row == null ? null : await runner.Open(row, viewer, tool, ct);
    }

    private IQueryable<CtfLabSession> Files(Guid sub, DateTime now) =>
        db.CtfLabSessions.AsNoTracking().Where(r => r.SavedUtc != null && r.Kind != "review" &&
            (r.Kind == "practice" && r.OwnerId == sub ||
                r.Kind == "event" && (r.TeamId != null || r.OwnerId == sub)
                && db.CtfActivities.Any(a => a.Id == r.ActivityId &&
                    db.CtfEventMembers.Any(m => m.EventId == a.EventId && m.UserSub == sub && m.TeamId == r.TeamId &&
                        (r.DeadlineUtc > now && m.LeftAtUtc == null ||
                         r.DeadlineUtc <= now && m.JoinedAtUtc < r.DeadlineUtc
                            && (m.LeftAtUtc == null || m.LeftAtUtc >= r.DeadlineUtc))))));

    internal async Task<CtfLabWorkspace[]> AccessibleFiles(Guid sub, CtfLabSettings p, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var rows = await (from r in Files(sub, now)
                          join a in db.CtfActivities on r.ActivityId equals a.Id
                          join v in db.CtfVersions on a.VersionId equals v.Id
                          orderby r.SavedUtc descending
                          select new { Session = r, v.Title }).ToArrayAsync(ct);
        return rows.Where(x => !(CtfLabRules.DeleteAfter(x.Session, p) <= now)).Select(x =>
            new CtfLabWorkspace(x.Session.Id, x.Title, x.Session.Kind == "practice" ? "Træning" :
                x.Session.TeamId == null ? "Konkurrence" : "Teamkonkurrence", x.Session.SavedUtc!.Value,
                CtfLabRules.DeleteAfter(x.Session, p))).ToArray();
    }

    internal async Task<CtfLabSession?> CanDownload(Guid sub, Guid id, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var row = await Files(sub, now).SingleOrDefaultAsync(r => r.Id == id, ct);
        if (row == null) return null;
        var settings = await db.CtfLabPolicies.AsNoTracking().SingleAsync(ct);
        return CtfLabRules.DeleteAfter(row, settings) <= now ? null : row;
    }
}
