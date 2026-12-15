using System.Text.Json;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Ctf;

public static class CtfScoring
{
    public static int Value(CtfActivity a, CtfVersion v) => a.FrozenPoints ??
        (v.Drop == 0 ? v.StartPoints : (int)Math.Max(v.MinPoints, (long)v.StartPoints - (long)v.Drop * a.AwardCount));

    public static CtfTaskRow Row(CtfActivity a, CtfVersion v, CtfProgress? progress) =>
        new(a.Id, v.Title, v.Category, Value(a, v), progress?.Found ?? 0, v.FlagCount, a.AwardCount,
            v.LabVersionId != null, progress?.CompletedAtUtc != null, progress?.Points ?? 0,
            a.FrozenPoints is null && v.Drop > 0 && Value(a, v) > v.MinPoints);

    public static async Task<CtfReceipt?> SubmitAsync(AppDbContext db, Guid sub, Guid id, string flag, CancellationToken ct)
    {
        var received = DateTime.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var activity = await db.CtfActivities.AsNoTracking().Where(a => a.Id == id)
            .Select(a => new { a.EventId }).SingleOrDefaultAsync(ct);
        if (activity == null) return null;

        // Same lock order as registration and release. A transfer cannot race the eligibility check.
        // Lock the profile too, to serialize personal awards across training and different contests.
        if (db.Database.IsNpgsql())
        {
            if (activity.EventId is Guid eventId)
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM ctf_events WHERE \"Id\" = {eventId} FOR UPDATE", ct);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM ctf_profiles WHERE \"UserSub\" = {sub} FOR UPDATE", ct);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM ctf_activities WHERE \"Id\" = {id} FOR UPDATE", ct);
        }
        // Judge the deadline by server receipt time, even if a concurrent submission held the lock.
        var play = await CtfAccess.OpenAsync(db, sub, id, ct, received);
        if (play == null) return null;
        var a = play.Activity;
        var v = play.Version;
        var p = await db.CtfProgress.SingleOrDefaultAsync(x => x.ActivityId == id && x.OwnerId == play.OwnerId, ct);
        CtfReceipt Result(bool correct, string message) => new(correct, message, Row(a, v, p));
        if (p?.CompletedAtUtc != null) return Result(true, "Opgaven er allerede løst.");

        var flags = CtfWorkshopContent.Render(v, play.OwnerId).Flags;
        var index = Array.IndexOf(flags, flag.Trim());
        if (index < 0) return Result(false, "Flaget passer ikke. Prøv igen.");
        var found = p == null ? [] : JsonSerializer.Deserialize<HashSet<int>>(p.FoundJson)!;
        if (!found.Add(index)) return Result(true, "Det flag er allerede fundet.");
        if (p == null)
        {
            p = new CtfProgress { ActivityId = id, OwnerId = play.OwnerId, ChallengeId = a.ChallengeId };
            db.CtfProgress.Add(p);
        }
        p.Found = found.Count;
        p.FoundJson = JsonSerializer.Serialize(found);
        var message = $"Korrekt. I alt {found.Count} af {flags.Length} flag.";
        if (found.Count == flags.Length)
        {
            p.CompletedAtUtc = received;
            if (await CtfAccess.ExclusionAsync(db, play, ct) is { } reason)
                message = $"Opgaven er løst. {reason}";
            else
            {
                p.Points = Value(a, v);
                if (p.Points > 0)
                {
                    p.Personal = play.TeamId is null && !await db.CtfProgress.AnyAsync(x =>
                        x.Personal && x.OwnerId == sub && x.ChallengeId == a.ChallengeId, ct);
                    a.AwardCount++;
                }
                message = play.TeamName != null ? $"{play.TeamName} fik {p.Points} point."
                    : p.Personal ? $"Du fik {p.Points} point."
                    : $"{p.Points} konkurrencepoint. Du har allerede fået personlige point for opgaven.";
            }
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Result(true, message);
    }
}
