using System.Security.Cryptography;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Easter;

public interface IEasterHuntService
{
    Task<EasterSpawn> EncounterAsync(Guid subject, CancellationToken ct);
    Task<EasterHuntSummary> SummaryAsync(Guid subject, CancellationToken ct);
    Task<EasterClaim?> ClaimAsync(Guid subject, Guid encounter, CancellationToken ct);
}

public sealed class EasterHuntService(AppDbContext db, TimeProvider clock) : IEasterHuntService
{
    public const int CooldownSeconds = 120;
    public const int LifetimeSeconds = 600;

    public static EasterEggKind KindForRoll(int roll) => roll switch
    {
        >= 0 and < 700 => EasterHuntRules.Kinds[0],
        >= 700 and < 930 => EasterHuntRules.Kinds[1],
        >= 930 and < 990 => EasterHuntRules.Kinds[2],
        >= 990 and < 1000 => EasterHuntRules.Kinds[3],
        _ => throw new ArgumentOutOfRangeException(nameof(roll))
    };

    public async Task<EasterSpawn> EncounterAsync(Guid subject, CancellationToken ct)
    {
        var instant = clock.GetUtcNow();
        var now = instant.ToUnixTimeSeconds();
        var month = EasterHuntCalendar.MonthAt(instant);
        var player = await db.EasterHuntPlayers.AsNoTracking().SingleOrDefaultAsync(row => row.UserSub == subject, ct);
        if (player is null)
        {
            var fresh = new EasterHuntPlayer { UserSub = subject };
            db.EasterHuntPlayers.Add(fresh);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException)
            {
                // A concurrent tab may have created the same primary key. Other failures still surface.
                db.Entry(fresh).State = EntityState.Detached;
                if (!await db.EasterHuntPlayers.AsNoTracking().AnyAsync(row => row.UserSub == subject, ct)) throw;
            }
            player = await db.EasterHuntPlayers.AsNoTracking().SingleAsync(row => row.UserSub == subject, ct);
        }
        var active = await ActiveAsync(player, ct);
        if (Usable(active, month.Key, now)) return Spawn(active!, player.NextSpawnAtUnixSeconds);
        if (player.NextSpawnAtUnixSeconds > now) return new(null, At(player.NextSpawnAtUnixSeconds));

        var kind = KindForRoll(RandomNumberGenerator.GetInt32(1000));
        var egg = new EasterHuntEncounter
        {
            Id = Guid.NewGuid(), UserSub = subject, Month = month.Key, Rarity = kind.Id, Points = kind.Points,
            IssuedAtUnixSeconds = now, ExpiresAtUnixSeconds = Math.Min(now + LifetimeSeconds, month.EndsAtUnixSeconds)
        };
        // Compare-and-swap locks this player's cooldown across tabs and app instances. The encounter
        // insert and cooldown change commit together, so retries cannot leave an invisible reservation.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var reserved = await db.EasterHuntPlayers.Where(row => row.UserSub == subject
                && row.ActiveEncounterId == player.ActiveEncounterId && row.NextSpawnAtUnixSeconds <= now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.ActiveEncounterId, (Guid?)egg.Id)
                .SetProperty(row => row.NextSpawnAtUnixSeconds, now + CooldownSeconds), ct);
        if (reserved == 1)
        {
            db.EasterHuntEncounters.Add(egg);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Spawn(egg, now + CooldownSeconds);
        }
        await tx.RollbackAsync(ct);
        player = await db.EasterHuntPlayers.AsNoTracking().SingleAsync(row => row.UserSub == subject, ct);
        active = await ActiveAsync(player, ct);
        return Usable(active, month.Key, now) ? Spawn(active!, player.NextSpawnAtUnixSeconds)
            : new(null, At(Math.Max(now + 1, player.NextSpawnAtUnixSeconds)));
    }

    public async Task<EasterClaim?> ClaimAsync(Guid subject, Guid encounter, CancellationToken ct)
    {
        var instant = clock.GetUtcNow();
        var now = instant.ToUnixTimeSeconds();
        var month = EasterHuntCalendar.MonthAt(instant).Key;
        var written = await db.EasterHuntEncounters.Where(row => row.Id == encounter && row.UserSub == subject
                && row.Month == month && row.ExpiresAtUnixSeconds > now && row.ClaimedAtUnixSeconds == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.ClaimedAtUnixSeconds, (long?)now), ct);
        var egg = await db.EasterHuntEncounters.AsNoTracking().SingleOrDefaultAsync(row => row.Id == encounter && row.UserSub == subject, ct);
        if (egg?.ClaimedAtUnixSeconds is null) return null;
        return new(egg.Id, egg.Rarity, egg.Points, written == 0, await SummaryAsync(subject, ct));
    }

    public async Task<EasterHuntSummary> SummaryAsync(Guid subject, CancellationToken ct)
    {
        var instant = clock.GetUtcNow();
        var month = EasterHuntCalendar.MonthAt(instant);
        var previous = EasterHuntCalendar.MonthAt(instant, -1);
        var totals = await db.EasterHuntEncounters.AsNoTracking()
            .Where(row => (row.Month == month.Key || row.Month == previous.Key) && row.ClaimedAtUnixSeconds != null)
            .GroupBy(row => new { row.UserSub, row.Month, row.Rarity })
            .Select(group => new RarityTotal(group.Key.UserSub, group.Key.Month, group.Key.Rarity,
                group.Sum(row => row.Points), group.Count()))
            .ToArrayAsync(ct);
        var users = totals.Select(row => row.Subject).Append(subject).Distinct().ToArray();
        var profiles = await db.ProfileNames.AsNoTracking().Where(row => users.Contains(row.UserSub))
            .Select(row => new { row.UserSub, row.DisplayName }).ToArrayAsync(ct);
        var names = profiles.Where(row => ValidName(row.DisplayName)).ToDictionary(row => row.UserSub, row => row.DisplayName.Trim());

        var currentEggs = totals.Where(row => row.Month == month.Key).ToArray();
        var currentPlayers = PlayerTotals(currentEggs).ToArray();
        var current = Rank(currentPlayers, names, subject);
        var last = Rank(PlayerTotals(totals.Where(row => row.Month == previous.Key)), names, subject);
        var me = currentPlayers.SingleOrDefault(row => row.Subject == subject);
        return new(month.Key, month.Label, me?.Points ?? 0, me?.Eggs ?? 0,
            current.FirstOrDefault(row => row.IsMe)?.Rank, !names.ContainsKey(subject), current,
            previous.Label, last.Where(row => row.Rank == 1).ToArray())
        {
            EggCounts = me?.EggCounts ?? CountEggs([]),
            GlobalEggs = currentEggs.Sum(row => row.Eggs),
            GlobalEggCounts = CountEggs(currentEggs)
        };
    }

    private Task<EasterHuntEncounter?> ActiveAsync(EasterHuntPlayer player, CancellationToken ct) =>
        db.EasterHuntEncounters.AsNoTracking().SingleOrDefaultAsync(row => row.Id == player.ActiveEncounterId && row.UserSub == player.UserSub, ct);
    private static bool Usable(EasterHuntEncounter? egg, string month, long now) => egg is not null
        && egg.ClaimedAtUnixSeconds is null && egg.ExpiresAtUnixSeconds > now && egg.Month == month;
    private static EasterSpawn Spawn(EasterHuntEncounter egg, long retry) => new(
        new(egg.Id, egg.Rarity, EasterHuntRules.Kinds.Single(kind => kind.Id == egg.Rarity).Name, egg.Points, At(egg.ExpiresAtUnixSeconds)), At(retry));
    private static DateTimeOffset At(long seconds) => DateTimeOffset.FromUnixTimeSeconds(seconds);
    private static bool ValidName(string name) => ProfileNameRules.TryNormalize(name, out var value) && value is not null && !value.Contains('@');
    private static IEnumerable<PlayerTotal> PlayerTotals(IEnumerable<RarityTotal> totals) =>
        totals.GroupBy(row => row.Subject)
            .Select(group => new PlayerTotal(group.Key, group.Sum(row => row.Points), group.Sum(row => row.Eggs), CountEggs(group)));

    private static IReadOnlyList<EasterEggCount> CountEggs(IEnumerable<RarityTotal> totals)
    {
        var counts = totals.GroupBy(row => row.Rarity)
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Eggs));
        return EasterHuntRules.Kinds.Select(kind => new EasterEggCount(kind.Id, counts.GetValueOrDefault(kind.Id))).ToArray();
    }

    private static IReadOnlyList<EasterHuntEntry> Rank(IEnumerable<PlayerTotal> totals, Dictionary<Guid, string> names, Guid subject)
    {
        var result = new List<EasterHuntEntry>();
        int? previous = null;
        var rank = 0;
        foreach (var total in totals.Where(row => names.ContainsKey(row.Subject)).OrderByDescending(row => row.Points)
                     .ThenBy(row => names[row.Subject], StringComparer.Ordinal).ThenBy(row => row.Subject))
        {
            if (previous != total.Points) rank = result.Count + 1;
            result.Add(new(rank, names[total.Subject], total.Points, total.Eggs, total.Subject == subject)
            {
                EggCounts = total.EggCounts
            });
            previous = total.Points;
        }
        return result;
    }
    private sealed record RarityTotal(Guid Subject, string Month, string Rarity, int Points, int Eggs);
    private sealed record PlayerTotal(Guid Subject, int Points, int Eggs, IReadOnlyList<EasterEggCount> EggCounts);
}
