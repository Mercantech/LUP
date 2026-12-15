using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Ctf.Labs;

public sealed partial class CtfLabService
{
    internal async Task<Guid[]> Due(CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var p = await PolicyForUpdate(ct);
        var now = DateTime.UtcNow;
        var count = await db.CtfLabSessions.CountAsync(x => x.State != "stopped" && x.State != "queued", ct);
        if (count < p.Capacity)
        {
            var next = await db.CtfLabSessions.Where(x => x.State == "queued")
                .OrderBy(x => x.RequestedUtc).ThenBy(x => x.Id).Take(Math.Min(100, p.Capacity - count)).ToListAsync(ct);
            foreach (var row in next)
            {
                row.State = "starting";
                row.ExpiresUtc = CtfLabRules.Limit(now.AddMinutes(p.LifetimeMinutes), row.DeadlineUtc);
                row.Revision++;
            }
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        var practice = now.AddDays(-p.PracticeDays);
        var competition = now.AddDays(-p.CompetitionDays);
        return await db.CtfLabSessions.AsNoTracking().Where(r =>
            (r.NextAttemptUtc == null || r.NextAttemptUtc <= now)
            && (r.State != "queued" && r.State != "stopped"
                || r.State == "queued" && r.DeadlineUtc <= now
                || r.State == "stopped" && (r.DeadlineUtc <= competition ||
                    r.DeadlineUtc == null && r.LastActivityUtc <= practice)))
            .OrderBy(r => r.NextAttemptUtc).ThenBy(r => r.RequestedUtc)
            .Select(r => r.Id).Take(250).ToArrayAsync(ct);
    }

    private static void ApplyRemote(CtfLabSession row, CtfLabRemote remote, DateTime now)
    {
        if (remote.SavedUtc is { Kind: DateTimeKind.Utc } saved && saved <= now.AddMinutes(1)
            && (row.SavedUtc == null || row.SavedUtc < saved)) row.SavedUtc = saved;
        if (remote.LastActivityUtc is { Kind: DateTimeKind.Utc } last && last <= now.AddMinutes(1)
            && row.LastActivityUtc < last) row.LastActivityUtc = last;
        row.SaveFailed = remote.BackupFailed;
    }

    internal async Task Refresh(Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var row = await ForUpdate(id, ct);
        var now = DateTime.UtcNow;
        if (row == null || row.NextAttemptUtc > now) return;
        var p = await db.CtfLabPolicies.AsNoTracking().SingleAsync(ct);
        try
        {
            if (row.State == "stopped")
            {
                if (!(CtfLabRules.DeleteAfter(row, p) <= now)) return;
                await runner.Purge(row, ct);
                db.CtfLabSessions.Remove(row);
            }
            else if (row.State == "queued")
            {
                if (!(row.DeadlineUtc <= now)) return;
                row.State = "stopped";
            }
            else
            {
                CtfLabRemote remote;
                if (CtfLabRules.Expired(row, now)) row.State = "stopping";
                if (row.State == "starting")
                {
                    var access = await Access(row.RequestedBySub, row.ActivityId, row.Kind == "review", ct);
                    if (access?.OwnerId != row.OwnerId || access.Lab.Id != row.LabVersionId)
                        row.State = "stopping";
                    remote = row.State == "stopping" ? await runner.Action(row, "stop", p, ct)
                        : await runner.Start(row, access!, p, ct);
                }
                else remote = await runner.Action(row, row.State == "stopping" ? "stop" : "sync", p, ct);

                ApplyRemote(row, remote, now);
                if (remote.State == "closed" && !remote.BackupFailed)
                {
                    row.State = "stopped";
                    row.NextAttemptUtc = null;
                }
                else if (remote.State == "ready" && row.State != "stopping")
                {
                    row.State = "active";
                    row.StartedAtUtc ??= now;
                    row.NextAttemptUtc = CtfLabRules.Limit(now.AddSeconds(25), row.ExpiresUtc);
                }
                else
                {
                    if (remote.State == "failed" || remote.State == "closed") row.State = "stopping";
                    row.NextAttemptUtc = now.AddSeconds(5);
                }
            }
        }
        catch (CtfLabUnavailable)
        {
            // Reserve the slot until the controller confirms close, including the final backup.
            row.NextAttemptUtc = now.AddSeconds(15);
            row.SaveFailed = true;
        }
        row.Revision++;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}

internal sealed class CtfLabMaintenance(IServiceScopeFactory scopes, CtfLabRunner runner,
    IConfiguration config, ILogger<CtfLabMaintenance> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!runner.Configured || config.GetValue<bool>("PreviewWorker:Only")) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(4));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var due = await scope.ServiceProvider.GetRequiredService<CtfLabService>().Due(ct);
                await Parallel.ForEachAsync(due, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = 8 },
                    async (id, token) =>
                    {
                        await using var child = scopes.CreateAsyncScope();
                        await child.ServiceProvider.GetRequiredService<CtfLabService>().Refresh(id, token);
                    });
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log.LogWarning("CTF maintenance could not complete its pass ({Failure}). Retrying.", ex.GetType().Name);
            }
        }
    }
}
