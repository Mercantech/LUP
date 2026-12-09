using System.Security.Claims;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Easter;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed class EasterHuntTests : IAsyncLifetime
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly Clock clock = new(DateTimeOffset.Parse("2026-03-15T12:00:00Z"));
    private AppDbContext Open() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
    public async Task InitializeAsync()
    {
        SQLitePCL.Batteries_V2.Init();
        await connection.OpenAsync();
        await using var db = Open();
        await db.Database.EnsureCreatedAsync();
    }
    public async Task DisposeAsync() => await connection.DisposeAsync();

    [Fact]
    public void RarityDistributionAndDisplayedChancesMatchServerRolls()
    {
        var rolls = Enumerable.Range(0, EasterHuntRules.RollCount).Select(EasterHuntService.KindForRoll).ToArray();
        Assert.Equal([700, 230, 60, 10], EasterHuntRules.Kinds.Select(kind => rolls.Count(roll => roll.Id == kind.Id)));
        Assert.Equal(100, EasterHuntRules.Kinds.Sum(kind => kind.ChancePercent));
        Assert.All(EasterHuntRules.Kinds, kind =>
            Assert.Equal(kind.ChancePercent * EasterHuntRules.RollCount, rolls.Count(roll => roll.Id == kind.Id) * 100));
        Assert.Equal([1, 3, 8, 20], EasterHuntRules.Kinds.Select(kind => kind.Points));
        Assert.Throws<ArgumentOutOfRangeException>(() => EasterHuntService.KindForRoll(1000));
        Assert.Throws<ArgumentOutOfRangeException>(() => EasterHuntService.KindForRoll(-1));
    }

    [Fact]
    public async Task RefreshReturnsTheSameEggAndClaimingCannotBypassThePersistentCooldown()
    {
        var subject = Guid.NewGuid();
        await using var db = Open();
        var hunt = new EasterHuntService(db, clock);
        var first = await hunt.EncounterAsync(subject, default);
        Assert.NotNull(first.Egg);
        Assert.Equal(clock.Now.AddMinutes(10), first.Egg.ExpiresAt);
        Assert.Equal(clock.Now.AddMinutes(2), first.RetryAt);
        Assert.Equal(first.Egg, (await hunt.EncounterAsync(subject, default)).Egg);
        var receipt = await hunt.ClaimAsync(subject, first.Egg.Id, default);
        Assert.NotNull(receipt);
        Assert.False(receipt.AlreadyCollected);
        Assert.Equal(first.Egg.Points, receipt.Points);
        Assert.Equal(first.Egg.Points, receipt.Summary.Points);
        Assert.Equal(new EasterEggCount(first.Egg.Rarity, 1), Assert.Single(receipt.Summary.EggCounts, row => row.Count != 0));
        Assert.Equal(1, receipt.Summary.GlobalEggs);
        Assert.Equal(new EasterEggCount(first.Egg.Rarity, 1), Assert.Single(receipt.Summary.GlobalEggCounts, row => row.Count != 0));
        Assert.True(receipt.Summary.NeedsProfileName);
        Assert.Null((await hunt.EncounterAsync(subject, default)).Egg);
        clock.Now = clock.Now.AddSeconds(119);
        Assert.Null((await hunt.EncounterAsync(subject, default)).Egg);
        clock.Now = clock.Now.AddSeconds(1);
        var next = await hunt.EncounterAsync(subject, default);
        Assert.NotNull(next.Egg);
        Assert.NotEqual(first.Egg.Id, next.Egg.Id);
        Assert.Equal(2, await db.EasterHuntEncounters.CountAsync());
    }

    [Fact]
    public async Task ClaimIsAtomicOwnedAndIdempotentEvenWhenTheResponseIsRetriedAfterExpiry()
    {
        var subject = Guid.NewGuid();
        await using var db = Open();
        var hunt = new EasterHuntService(db, clock);
        var spawn = await hunt.EncounterAsync(subject, default);
        var egg = spawn.Egg!;
        Assert.Null(await hunt.ClaimAsync(Guid.NewGuid(), egg.Id, default));
        Assert.Null(await hunt.ClaimAsync(subject, Guid.NewGuid(), default));
        var first = await hunt.ClaimAsync(subject, egg.Id, default);
        clock.Now = clock.Now.AddHours(1);
        var retry = await hunt.ClaimAsync(subject, egg.Id, default);
        Assert.NotNull(first);
        Assert.NotNull(retry);
        Assert.True(retry.AlreadyCollected);
        Assert.Equal(first.Points, retry.Points);
        Assert.Equal(1, retry.Summary.Eggs);
        Assert.Equal(egg.Points, retry.Summary.Points);
        Assert.Single(await db.EasterHuntEncounters.Where(row => row.ClaimedAtUnixSeconds != null).ToArrayAsync());
    }

    [Fact]
    public async Task ExpiredEggsCannotBeClaimedAndNewMonthNeverReceivesOldEggPoints()
    {
        clock.Now = DateTimeOffset.Parse("2026-03-31T21:59:59Z"); // Copenhagen is already on daylight saving time.
        var subject = Guid.NewGuid();
        await using var db = Open();
        var hunt = new EasterHuntService(db, clock);
        var egg = (await hunt.EncounterAsync(subject, default)).Egg!;
        Assert.Equal(DateTimeOffset.Parse("2026-03-31T22:00:00Z"), egg.ExpiresAt);
        clock.Now = clock.Now.AddSeconds(1);
        Assert.Null(await hunt.ClaimAsync(subject, egg.Id, default));
        var april = await hunt.SummaryAsync(subject, default);
        Assert.Equal("2026-04", april.Month);
        Assert.Equal(0, april.Points);
        Assert.Null((await hunt.EncounterAsync(subject, default)).Egg); // Month boundary does not reset cooldown.
        clock.Now = clock.Now.AddMinutes(2);
        var next = (await hunt.EncounterAsync(subject, default)).Egg!;
        clock.Now = next.ExpiresAt;
        Assert.Null(await hunt.ClaimAsync(subject, next.Id, default));
    }

    [Theory]
    [InlineData("2026-01-31T22:59:59Z", "2026-01")]
    [InlineData("2026-01-31T23:00:00Z", "2026-02")]
    [InlineData("2026-03-31T21:59:59Z", "2026-03")]
    [InlineData("2026-03-31T22:00:00Z", "2026-04")]
    public void CalendarUsesDanishMonthIncludingSummerTime(string timestamp, string month) =>
        Assert.Equal(month, EasterHuntCalendar.MonthAt(DateTimeOffset.Parse(timestamp)).Key);

    [Fact]
    public async Task WeightedPointsRankBeforeEggCountAndEqualPointsShareRankAndPreviousMonthWin()
    {
        await using var db = Open();
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var c = Guid.NewGuid(); var privateUser = Guid.NewGuid();
        db.ProfileNames.AddRange(new ProfileName { UserSub = a, DisplayName = "Alma" },
            new() { UserSub = b, DisplayName = "Bo" }, new() { UserSub = c, DisplayName = "Cleo" },
            new() { UserSub = privateUser, DisplayName = "mail@example.dk" });
        foreach (var subject in new[] { a, b, c, privateUser }) db.EasterHuntPlayers.Add(new() { UserSub = subject });
        db.EasterHuntEncounters.AddRange(Collected(a, "2026-03", "epic", 8), Collected(b, "2026-03", "epic", 8),
            Collected(c, "2026-03", "rare", 3), Collected(c, "2026-03", "rare", 3),
            Collected(privateUser, "2026-03", "golden", 20), Collected(a, "2026-02", "golden", 20),
            Collected(b, "2026-02", "golden", 20));
        await db.SaveChangesAsync();
        var summary = await new EasterHuntService(db, clock).SummaryAsync(c, default);
        Assert.Equal([1, 1, 3], summary.Leaders.Select(row => row.Rank));
        Assert.Equal([8, 8, 6], summary.Leaders.Select(row => row.Points));
        Assert.Equal([1, 1, 2], summary.Leaders.Select(row => row.Eggs));
        Assert.Equal(3, summary.Rank);
        Assert.Equal(2, summary.PreviousWinners.Count);
        Assert.All(summary.PreviousWinners, row => Assert.Equal(1, row.Rank));
        var serialized = JsonSerializer.Serialize(summary);
        Assert.DoesNotContain("@", serialized);
        Assert.DoesNotContain(a.ToString(), serialized);
        Assert.DoesNotContain("UserSub", serialized);
    }

    [Fact]
    public async Task MonthlyDistributionCountsOnlyClaimsAndIncludesEveryPlayerInGlobalTotals()
    {
        await using var db = Open();
        var collector = Guid.NewGuid();
        var anonymous = Guid.NewGuid();
        db.ProfileNames.Add(new() { UserSub = collector, DisplayName = "Alma" });
        db.EasterHuntPlayers.AddRange(new EasterHuntPlayer { UserSub = collector }, new() { UserSub = anonymous });
        foreach (var kind in EasterHuntRules.Kinds)
            db.EasterHuntEncounters.Add(Collected(collector, "2026-03", kind.Id, kind.Points));
        db.EasterHuntEncounters.AddRange(
            Collected(anonymous, "2026-03", "rare", 3),
            Collected(collector, "2026-02", "golden", 20),
            Collected(collector, "2026-01", "epic", 8));
        var unclaimed = Collected(collector, "2026-03", "rare", 3);
        unclaimed.ClaimedAtUnixSeconds = null;
        db.EasterHuntEncounters.Add(unclaimed);

        for (var index = 1; index <= 10; index++)
        {
            var subject = Guid.NewGuid();
            db.ProfileNames.Add(new() { UserSub = subject, DisplayName = $"Spiller {index}" });
            db.EasterHuntPlayers.Add(new() { UserSub = subject });
            db.EasterHuntEncounters.Add(Collected(subject, "2026-03", "common", 1));
        }
        await db.SaveChangesAsync();

        var hunt = new EasterHuntService(db, clock);
        var summary = await hunt.SummaryAsync(collector, default);
        Assert.Equal(4, summary.Eggs);
        Assert.Equal(32, summary.Points);
        Assert.Equal(EasterHuntRules.Kinds.Select(kind => kind.Id), summary.EggCounts.Select(row => row.Rarity));
        Assert.Equal([1, 1, 1, 1], summary.EggCounts.Select(row => row.Count));
        Assert.Equal(15, summary.GlobalEggs);
        Assert.Equal(EasterHuntRules.Kinds.Select(kind => kind.Id), summary.GlobalEggCounts.Select(row => row.Rarity));
        Assert.Equal([11, 2, 1, 1], summary.GlobalEggCounts.Select(row => row.Count));
        Assert.Equal(11, summary.Leaders.Count);
        Assert.Equal(summary.EggCounts, summary.Leaders[0].EggCounts);
        Assert.All(summary.Leaders.Skip(1), row =>
        {
            Assert.Equal(1, row.Eggs);
            Assert.Equal([1, 0, 0, 0], row.EggCounts.Select(egg => egg.Count));
        });
        Assert.Equal([0, 0, 0, 1], Assert.Single(summary.PreviousWinners).EggCounts.Select(row => row.Count));

        var newcomer = await hunt.SummaryAsync(Guid.NewGuid(), default);
        Assert.Equal(0, newcomer.Eggs);
        Assert.Null(newcomer.Rank);
        Assert.Equal([0, 0, 0, 0], newcomer.EggCounts.Select(row => row.Count));
        Assert.Equal(summary.GlobalEggCounts, newcomer.GlobalEggCounts);
    }

    [Fact]
    public async Task TwoConcurrentClaimsAndSpawnsHaveOneDatabaseEffectAcrossIndependentContexts()
    {
        var path = Path.Combine(Path.GetTempPath(), "lup-easter-" + Guid.NewGuid().ToString("N") + ".sqlite");
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={path};Default Timeout=20;Pooling=False").Options;
        var subject = Guid.NewGuid();
        try
        {
            await using (var setup = new AppDbContext(options)) await setup.Database.EnsureCreatedAsync();
            var spawns = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
            {
                await using var db = new AppDbContext(options);
                return await new EasterHuntService(db, clock).EncounterAsync(subject, default);
            })));
            var id = spawns[0].Egg!.Id;
            Assert.All(spawns, spawn => Assert.Equal(id, spawn.Egg?.Id));
            var receipts = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
            {
                await using var db = new AppDbContext(options);
                return await new EasterHuntService(db, clock).ClaimAsync(subject, id, default);
            })));
            Assert.Single(receipts, result => result is { AlreadyCollected: false });
            Assert.All(receipts, receipt => { Assert.NotNull(receipt); Assert.Equal(1, receipt.Summary.Eggs); });
            await using var verify = new AppDbContext(options);
            Assert.Equal(1, await verify.EasterHuntEncounters.CountAsync());
            Assert.Equal(1, await verify.EasterHuntPlayers.CountAsync());
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task ControllersRequireAuthenticationAndMatchingAccountForEveryWrite()
    {
        await using var db = Open();
        var subject = Guid.NewGuid();
        var controller = new EasterHuntController(new EasterHuntService(db, clock))
        { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };
        Assert.IsType<UnauthorizedResult>(await controller.Summary(default));
        Assert.IsType<UnauthorizedResult>(await controller.Encounter(default));
        Assert.IsType<UnauthorizedResult>(await controller.Claim(Guid.NewGuid(), default));
        controller.HttpContext.User = new(new ClaimsIdentity([new Claim("sub", subject.ToString())], "test"));
        Assert.IsType<ConflictObjectResult>(await controller.Encounter(default));
        Assert.IsType<ConflictObjectResult>(await controller.Claim(Guid.NewGuid(), default));
        controller.Request.Headers[ProfileNameRules.SubjectHeader] = Guid.NewGuid().ToString();
        Assert.IsType<ConflictObjectResult>(await controller.Summary(default));
        controller.Request.Headers[ProfileNameRules.SubjectHeader] = subject.ToString();
        Assert.IsType<OkObjectResult>(await controller.Encounter(default));
    }

    private EasterHuntEncounter Collected(Guid subject, string month, string rarity, int points) => new()
    {
        Id = Guid.NewGuid(), UserSub = subject, Month = month, Rarity = rarity, Points = points,
        IssuedAtUnixSeconds = clock.Now.ToUnixTimeSeconds() - 10,
        ExpiresAtUnixSeconds = clock.Now.ToUnixTimeSeconds() + 100,
        ClaimedAtUnixSeconds = clock.Now.ToUnixTimeSeconds()
    };
    private sealed class Clock(DateTimeOffset instant) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = instant;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
