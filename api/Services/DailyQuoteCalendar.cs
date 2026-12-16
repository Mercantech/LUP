using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Services;

internal static class DailyQuoteCalendar
{
    private static readonly TimeZoneInfo Denmark = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");

    public static DateOnly Today(TimeProvider clock) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Denmark).DateTime);

    // All writers, including the first visitor of a new day, use the same transaction lock across replicas.
    public static Task LockAsync(AppDbContext db, CancellationToken ct) => db.Database.IsNpgsql()
        ? db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtext('daily_quotes'))", ct)
        : Task.CompletedTask;

    internal sealed record Pick(DailyQuoteToday Quote, Guid? AutomaticId, string? ReferenceUrl);

    private static Task<Pick?> PublishedAsync(AppDbContext db, DateOnly day, CancellationToken ct) =>
        db.DailyQuotes.AsNoTracking()
            .Where(q => !q.Dismissed && (q.Day == day || (q.InPool == true && q.LastAutomaticDay == day)))
            .OrderBy(q => q.Day == day ? 0 : 1)
            .Select(q => new Pick(new DailyQuoteToday(day, q.Text, q.Source),
                q.Day == day ? null : q.Id, q.ReferenceUrl))
            .FirstOrDefaultAsync(ct);

    private static IQueryable<DailyQuote> Active(AppDbContext db) =>
        db.DailyQuotes.Where(q => q.InPool == true && !q.Dismissed);

    public static async Task<Pick?> CurrentAsync(AppDbContext db, DateOnly day, CancellationToken ct)
    {
        var current = await PublishedAsync(db, day, ct);
        if (current is not null || !await Active(db).AnyAsync(ct)) return current;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(db, ct);
        current = await PublishedAsync(db, day, ct);
        if (current is not null) return current;

        // Prefer unseen quotes, then the one least recently shown. A manual date is independent
        // of the rotation, so undoing a manual override can immediately restore today's pick.
        var next = await Active(db)
            .OrderBy(q => q.Day < day && (q.LastAutomaticDay == null || q.Day > q.LastAutomaticDay)
                ? q.Day ?? DateOnly.MinValue : q.LastAutomaticDay ?? DateOnly.MinValue)
            .ThenBy(q => q.Id)
            .FirstOrDefaultAsync(ct);
        if (next is null) return null;

        next.LastAutomaticDay = day;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(new(day, next.Text, next.Source), next.Id, next.ReferenceUrl);
    }
}
