using System.Security.Claims;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts.City;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Mercantec.Tech.Api.Tests;

public sealed class CityTests : IAsyncLifetime
{
    private readonly SqliteConnection _sqlite = new("Data Source=:memory:");
    private readonly TestClock _clock = new();
    private DbContextOptions<AppDbContext> _options = null!;

    public async Task InitializeAsync()
    {
        SQLitePCL.Batteries_V2.Init();
        await _sqlite.OpenAsync();
        _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_sqlite).Options;
        await using var db = new AppDbContext(_options);
        await db.Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync() => _sqlite.DisposeAsync().AsTask();

    [Fact]
    public async Task OpeningRequiresAnAccountAndOnlyOwnerActionsCanRenewTheDeadline()
    {
        var owner = Guid.NewGuid();
        var visitor = Guid.NewGuid();
        Assert.True(Attribute.IsDefined(typeof(CityController), typeof(AuthorizeAttribute)));
        Assert.IsType<UnauthorizedResult>(await Call(null, c => c.Open(new(Guid.NewGuid()), default)));
        Assert.IsType<ConflictObjectResult>(await Call(visitor, c => c.Open(new(Guid.NewGuid(), owner), default)));
        Assert.False(Ok<CityCard>(await Call(owner, c => c.Card(default))).ShowCard);
        Assert.IsType<NotFoundObjectResult>(await Call(owner, c => c.Me(default)));

        var request = new CityOpenRequest(Guid.NewGuid(), owner);
        var city = Ok<CityView>(await Call(owner, c => c.Open(request, default)));
        Assert.NotEqual(owner, city.CityId);
        Assert.Equal(_clock.Now.AddHours(24), city.State.ActiveUntil);
        var work = new CityActionRequest(Guid.NewGuid(), owner, city.State.Revision, new("work", 0));
        Assert.IsType<ConflictObjectResult>(await Call(visitor, c => c.Act(work, default)));
        var worked = Ok<CityView>(await Call(owner, c => c.Act(work, default)));
        Assert.True(worked.State.Inventory[0] > 0);
        var repeated = Ok<CityView>(await Call(owner, c => c.Act(work, default)));
        Assert.Equal(worked.State.Inventory, repeated.State.Inventory);
        Assert.Equal(worked.State.Revision, repeated.State.Revision);
        Assert.IsType<ConflictObjectResult>(await Call(owner, c => c.Act(work with { OperationId = Guid.NewGuid() }, default)));
        Assert.IsType<ConflictObjectResult>(await Call(owner, c => c.Act(work with { Action = new("upgrade") }, default)));
        var settings = new CitySettingsRequest(Guid.NewGuid(), owner, worked.State.Revision, true, true);
        Ok<CityView>(await Call(owner, c => c.Settings(settings, default)));
        _clock.Now = _clock.Now.AddDays(2);
        Assert.True(Ok<CityCard>(await Call(owner, c => c.Card(default))).ShowCard);
        var visit = Ok<CityVisit>(await Call(visitor, c => c.Visit(city.CityId, default)));
        var json = JsonSerializer.Serialize(visit);
        Assert.DoesNotContain(owner.ToString(), json);
        Assert.DoesNotContain("Coins", json);
        Assert.DoesNotContain("Inventory", json);
        Assert.Equal(city.State.ActiveUntil, (await Me(owner)).State.ActiveUntil);
        var old = Ok<CityView>(await Call(owner, c => c.Open(request, default)));
        Assert.Equal(city.State.ActiveUntil, old.State.ActiveUntil);
        var reopened = await Open(owner);
        Assert.Equal(_clock.Now.AddHours(24), reopened.State.ActiveUntil);
        Assert.Equal(city.CityId, reopened.CityId);
        Assert.Equal(worked.State.Inventory, reopened.State.Inventory);
    }

    [Fact]
    public async Task ReopeningReportsAutomatedProductionAndSalesOnceAfterTheOfflineLimit()
    {
        var owner = Guid.NewGuid();
        await Open(owner);
        await Edit(owner, s => s.Buildings.ForEach(b => b.Hired = true));
        _clock.Now = _clock.Now.AddHours(48);
        var preview = await Me(owner);
        var returned = await Open(owner);
        Assert.True(returned.ReachedLimit);
        Assert.True(returned.Sold > 0);
        Assert.Equal(preview.State.Produced[0] + preview.State.Produced[1], returned.Made);
        Assert.Equal(preview.State.Produced[2], returned.Sold);
        Assert.Equal(preview.State.Coins, returned.Earned);
        var again = await Open(owner);
        Assert.False(again.ReachedLimit);
        Assert.Equal(0, again.Made + again.Sold + again.Earned);
    }

    [Fact]
    public async Task BulkUpgradesChargeTheServerPriceOnceAndRejectOutOfRangeCounts()
    {
        var city = await Open(Guid.NewGuid());
        var price = CityRules.UpgradeCost(city.State, 0, 5);
        await Edit(city.Subject, s => s.Coins = price);
        var request = new CityActionRequest(Guid.NewGuid(), city.Subject, city.State.Revision, new("upgrade", 0, Levels: 5), price);
        foreach (var expected in new long?[] { null, price - 1 })
        {
            var stale = request with { OperationId = Guid.NewGuid(), ExpectedCost = expected };
            Assert.IsType<UnprocessableEntityObjectResult>(await Call(city.Subject, c => c.Act(stale, default)));
        }
        var invalid = request with { OperationId = Guid.NewGuid(), Action = new("upgrade", 0, Levels: int.MaxValue) };
        Assert.IsType<UnprocessableEntityObjectResult>(await Call(city.Subject, c => c.Act(invalid, default)));
        Assert.Equal(price, (await Me(city.Subject)).State.Coins);
        var result = Ok<CityView>(await Call(city.Subject, c => c.Act(request, default)));
        Assert.Equal(0, result.State.Coins);
        Assert.Equal(6, result.State.Buildings[0].Level);
        var retry = Ok<CityView>(await Call(city.Subject, c => c.Act(request, default)));
        Assert.Equal(result.State.Revision, retry.State.Revision);
        Assert.Equal(6, retry.State.Buildings[0].Level);
    }

    [Fact]
    public async Task OnlyAcceptedFriendsCanHelpAndFailedGiftsDoNotConsumeTheDanishDay()
    {
        var a = await Open(Guid.NewGuid());
        var b = await Open(Guid.NewGuid());
        await Edit(a.Subject, s => s.Inventory[0] = 20);
        await Edit(b.Subject, s => s.Inventory[0] = CityRules.Capacity(s, 0));
        Assert.IsType<UnprocessableEntityObjectResult>(await Social(a, a, "bonus"));
        Assert.Equal(403, Assert.IsType<ObjectResult>(await Social(a, b, "gift")).StatusCode);
        a = Ok<CityView>(await Social(a, b, "request"));
        Assert.IsType<UnprocessableEntityObjectResult>(await Social(a, b, "accept"));
        Assert.Equal(403, Assert.IsType<ObjectResult>(await Social(a, b, "bonus")).StatusCode);
        var players = Ok<CityPlayer[]>(await Call(b.Subject, c => c.Players(null, default)));
        Assert.Equal("incoming", Assert.Single(players).Relation);
        b = Ok<CityView>(await Social(b, a, "decline"));
        a = Ok<CityView>(await Social(a, b, "request"));
        b = Ok<CityView>(await Social(b, a, "accept"));
        Assert.IsType<UnprocessableEntityObjectResult>(await Social(a, b, "gift"));
        Assert.Equal(20, (await Me(a.Subject)).State.Inventory[0]);
        await Edit(b.Subject, s => s.Inventory[0] = 0);
        var gift = new CitySocialRequest(Guid.NewGuid(), a.Subject, a.State.Revision, "gift", b.CityId);
        a = Ok<CityView>(await Call(a.Subject, c => c.Social(gift, default)));
        Ok<CityView>(await Call(a.Subject, c => c.Social(gift, default)));
        Assert.True(Ok<CityVisit>(await Call(a.Subject, c => c.Visit(b.CityId, default))).Player.GiftSent);
        Assert.IsType<UnprocessableEntityObjectResult>(await Social(a, b, "gift"));
        Assert.Equal(CityLimits.GiftQuantity, (await Me(b.Subject)).State.Inventory[0]);
        _clock.Now = _clock.Now.AddMinutes(2); // 22:59 UTC -> 00:01 Danish time in winter.
        a = Ok<CityView>(await Social(a, b, "gift"));
        var bonus = new CitySocialRequest(Guid.NewGuid(), a.Subject, a.State.Revision, "bonus", b.CityId, 1);
        a = Ok<CityView>(await Call(a.Subject, c => c.Social(bonus, default)));
        Ok<CityView>(await Call(a.Subject, c => c.Social(bonus, default)));
        Assert.IsType<UnprocessableEntityObjectResult>(await Social(a, b, "bonus", 1));
        var helped = await Me(b.Subject);
        Assert.Equal(2, helped.BonusesLeft);
        Assert.Equal(TimeSpan.TicksPerHour, helped.State.Buildings[1].BonusTicks);
        Assert.Equal(b.State.ActiveUntil, helped.State.ActiveUntil);
        Assert.Equal(2 * CityLimits.GiftQuantity, helped.State.Inventory[0]);
        a = Ok<CityView>(await Social(a, b, "remove"));
        Assert.Equal(403, Assert.IsType<ObjectResult>(await Social(a, b, "bonus")).StatusCode);
    }

    [Fact]
    public async Task MarketReservesStockChecksPricesAndCapacityAndDoesNotAwardProduction()
    {
        var seller = await Open(Guid.NewGuid());
        var buyer = await Open(Guid.NewGuid());
        await Edit(seller.Subject, s => s.Inventory[0] = 16);
        var command = new CityMarketRequest(Guid.NewGuid(), seller.Subject, seller.State.Revision, "list", 0, 10, 25);
        foreach (var bad in new[]
        {
            command with { Price = 0 }, command with { Price = long.MaxValue },
            command with { Quantity = -1 }, command with { Quantity = 17 }, command with { ItemId = int.MaxValue }
        })
            Assert.IsType<UnprocessableEntityObjectResult>(await Trade(bad));
        seller = Ok<CityView>(await Trade(command));
        Assert.Equal(6, seller.State.Inventory[0]);
        Assert.Equal(10, seller.State.Reserved[0]);
        var lot = Assert.Single(await Market(buyer.Subject));
        Assert.False(lot.Mine);
        var buy = Bid(buyer, lot);
        Assert.IsType<UnprocessableEntityObjectResult>(await Trade(Bid(seller, lot)));
        Assert.IsType<UnprocessableEntityObjectResult>(await Trade(buy));
        Assert.Equal(403, Assert.IsType<ObjectResult>(await Trade(buy with { Kind = "cancel" })).StatusCode);
        await Edit(buyer.Subject, s => { s.Coins = 50; s.Inventory[0] = 35; });
        Assert.IsType<ConflictObjectResult>(await Trade(buy with { Price = 1 }));
        Assert.IsType<UnprocessableEntityObjectResult>(await Trade(buy));
        await Edit(buyer.Subject, s => s.Inventory[0] = 0);
        var purchased = Ok<CityView>(await Trade(buy));
        Assert.Equal(25, purchased.State.Coins);
        Assert.Equal(10, purchased.State.Inventory[0]);
        Assert.Equal(0, purchased.State.Produced[0]);
        Assert.Equal(0, purchased.State.WeekProduction);
        seller = await Me(seller.Subject);
        Assert.Equal(25, seller.State.Coins);
        Assert.Equal(0, seller.State.Reserved[0]);
        Assert.Empty(await Market(buyer.Subject));
        seller = Ok<CityView>(await Trade(command with { OperationId = Guid.NewGuid(), Revision = seller.State.Revision, Quantity = 5 }));
        var listed = Assert.Single(await Market(seller.Subject));
        seller = Ok<CityView>(await Trade(Bid(seller, listed) with { Kind = "cancel" }));
        Assert.Equal(6, seller.State.Inventory[0]);
        Assert.Equal(0, seller.State.Reserved[0]);
        Assert.Empty(await Market(seller.Subject));
    }

    [Fact]
    public async Task DirectoryPagesIncludeAnonymousCitiesAndAllowSearchingTheirPublicName()
    {
        var me = await Open(Guid.NewGuid());
        await using var db = new AppDbContext(_options);
        for (int i = 0; i < 101; i++)
        {
            db.Cities.Add(new CityProfile
            {
                Id = Guid.Parse($"{i:x6}00-0000-0000-0000-000000000022"), UserSub = Guid.NewGuid(),
                StateJson = JsonSerializer.Serialize(CityRules.Create(_clock.Now)), Districts = 1
            });
        }
        await db.SaveChangesAsync();
        var first = Ok<CityPlayer[]>(await Call(me.Subject, c => c.Players(null, default)));
        var last = Assert.Single(Ok<CityPlayer[]>(await Call(me.Subject, c => c.Players(null, default, 100))));
        Assert.Equal(100, first.Length);
        Assert.DoesNotContain(first, p => p.CityId == last.CityId);
        var found = Assert.Single(Ok<CityPlayer[]>(await Call(me.Subject, c => c.Players(last.Name, default))));
        Assert.Equal(last, found);
    }

    [Fact]
    public async Task RankingsAreOptInGuardHoldMembershipAndShareRanks()
    {
        var me = await Open(Guid.NewGuid());
        var peer = await Open(Guid.NewGuid());
        var third = await Open(Guid.NewGuid());
        var hold = new Hold { Id = Guid.NewGuid(), Name = "H1", Forloeb = new Forloeb { Id = Guid.NewGuid(), Name = "H1" } };
        await using (var db = new AppDbContext(_options))
        {
            db.Memberships.Add(new Membership { Hold = hold, UserSub = me.Subject });
            db.ProfileNames.Add(new ProfileName { UserSub = me.Subject, DisplayName = "Fiktiv" });
            db.ProfileNames.Add(new ProfileName { UserSub = peer.Subject, DisplayName = "hidden@example.invalid" });
            await db.SaveChangesAsync();
        }
        foreach (var player in new[] { me, peer })
            Ok<CityView>(await Call(player.Subject, c => c.Settings(
                new(Guid.NewGuid(), player.Subject, player.State.Revision, false, true), default)));
        Assert.Equal("Fiktiv", Assert.Single(Ok<CityPlayer[]>(await Call(peer.Subject, c => c.Players("fikt", default)))).Name);
        foreach (var category in new[] { "size", "production", "weekly", "milestones" })
        {
            var ranking = Ok<CityRanking>(await Call(me.Subject, c => c.Ranking(category, "all", null, default)));
            Assert.Equal(2, ranking.Entries.Count);
            Assert.All(ranking.Entries, entry => Assert.Equal(1, entry.Rank));
            Assert.DoesNotContain("@", JsonSerializer.Serialize(ranking));
            Assert.Equal(me.CityId, ranking.Own!.CityId);
        }
        Assert.Equal(403, Assert.IsType<ObjectResult>(
            await Call(third.Subject, c => c.Ranking("size", "hold", hold.Id, default))).StatusCode);
        var group = Ok<CityRanking>(await Call(me.Subject, c => c.Ranking("size", "hold", hold.Id, default)));
        Assert.Equal(me.CityId, Assert.Single(group.Entries).CityId);
        var friends = Ok<CityRanking>(await Call(me.Subject, c => c.Ranking("size", "friends", null, default)));
        Assert.Single(friends.Entries);
        Ok<CityView>(await Social(await Me(me.Subject), peer, "request"));
        Ok<CityView>(await Social(await Me(peer.Subject), me, "accept"));
        friends = Ok<CityRanking>(await Call(me.Subject, c => c.Ranking("size", "friends", null, default)));
        Assert.Equal(2, friends.Entries.Count);
    }

    [PostgresFact]
    public async Task RealPostgresSerializesPurchasesCancellationsAndTheLastDailyBonus()
    {
        var pg = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("LUP_CITY_TEST_POSTGRES"));
        if (pg.Host is not ("127.0.0.1" or "localhost") || pg.Database?.EndsWith("_qa", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("Use an isolated local _qa database for City concurrency tests.");
        _options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(pg.ConnectionString).Options;
        Guid[] subjects = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        try
        {
            var owner = await Open(subjects[0]);
            var a = await Open(subjects[1]);
            var b = await Open(subjects[2]);
            var players = Ok<CityPlayer[]>(await Call(owner.Subject, c => c.Players(null, default)));
            Assert.Contains(players, p => p.CityId == a.CityId && p.Relation == "none");
            var matches = Ok<CityPlayer[]>(await Call(owner.Subject, c => c.Players(a.Name, default)));
            Assert.Contains(matches, p => p.CityId == a.CityId);
            Assert.Equal("none", Ok<CityVisit>(await Call(owner.Subject, c => c.Visit(a.CityId, default))).Player.Relation);
            owner = Ok<CityView>(await Call(owner.Subject, c => c.Settings(
                new(Guid.NewGuid(), owner.Subject, owner.State.Revision, true, true), default)));
            Assert.Equal(owner.CityId, Ok<CityRanking>(await Call(owner.Subject,
                c => c.Ranking("weekly", "all", null, default))).Own!.CityId);
            await Edit(owner.Subject, s => s.Inventory[0] = 20);
            await Edit(a.Subject, s => s.Coins = 100);
            await Edit(b.Subject, s => s.Coins = 100);
            var sell = new CityMarketRequest(Guid.NewGuid(), owner.Subject, owner.State.Revision, "list", 0, 5, 15);
            Ok<CityView>(await Trade(sell));
            var lot = (await Market(owner.Subject)).Single(l => l.Mine);
            var first = Bid(a, lot);
            var second = Bid(b, lot);
            var sale = await Task.WhenAll(Trade(first), Trade(second));
            var winner = Ok<CityView>(Assert.Single(sale.OfType<OkObjectResult>()));
            Assert.Single(sale.OfType<ConflictObjectResult>());
            var replay = Ok<CityView>(await Trade(winner.Subject == a.Subject ? first : second));
            Assert.Equal(5, replay.State.Inventory[0]);
            Assert.Equal(85, replay.State.Coins);
            owner = await Me(owner.Subject);
            Assert.Equal(15, owner.State.Coins);
            Assert.Equal(15, owner.State.Inventory[0]);
            Assert.Equal(0, owner.State.Reserved[0]);
            owner = Ok<CityView>(await Trade(sell with { OperationId = Guid.NewGuid(), Revision = owner.State.Revision }));
            lot = (await Market(owner.Subject)).Single(l => l.Mine);
            a = await Me(a.Subject);
            var race = await Task.WhenAll(Trade(Bid(owner, lot) with { Kind = "cancel" }), Trade(Bid(a, lot)));
            Assert.Single(race.OfType<OkObjectResult>());
            Assert.Single(race.OfType<ConflictObjectResult>());
            owner = await Me(owner.Subject);
            a = await Me(a.Subject);
            b = await Me(b.Subject);
            Assert.Equal(200, owner.State.Coins + a.State.Coins + b.State.Coins);
            Assert.Equal(20, owner.State.Inventory[0] + a.State.Inventory[0] + b.State.Inventory[0]);
            Assert.Equal(0, owner.State.Reserved[0]);
            a = Ok<CityView>(await Social(a, owner, "request"));
            b = Ok<CityView>(await Social(b, owner, "request"));
            owner = Ok<CityView>(await Social(owner, a, "accept"));
            owner = Ok<CityView>(await Social(owner, b, "accept"));
            await Edit(owner.Subject, s => { s.BonusDay = CityRules.Today(_clock.Now); s.BonusesToday = 2; });
            var help = await Task.WhenAll(Social(a, owner, "bonus", 0), Social(b, owner, "bonus", 1));
            Assert.Single(help.OfType<OkObjectResult>());
            Assert.Single(help.OfType<UnprocessableEntityObjectResult>());
            var helped = await Me(owner.Subject);
            Assert.Equal(0, helped.BonusesLeft);
            Assert.Single(helped.State.Buildings, building => building.BonusTicks > 0);
        }
        finally
        {
            await using var db = new AppDbContext(_options);
            await db.Cities.Where(c => subjects.Contains(c.UserSub)).ExecuteDeleteAsync();
        }
    }

    private async Task<IActionResult> Call(Guid? sub, Func<CityController, Task<IActionResult>> run)
    {
        await using var db = new AppDbContext(_options);
        var http = new DefaultHttpContext();
        if (sub is Guid subject)
            http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", subject.ToString())], "test"));
        return await run(new CityController(db, _clock) { ControllerContext = new() { HttpContext = http } });
    }

    private async Task Edit(Guid sub, Action<CityState> edit)
    {
        await using var db = new AppDbContext(_options);
        var row = await db.Cities.SingleAsync(p => p.UserSub == sub);
        var state = JsonSerializer.Deserialize<CityState>(row.StateJson)!;
        edit(state);
        row.StateJson = JsonSerializer.Serialize(state);
        await db.SaveChangesAsync();
    }

    private async Task<CityView> Open(Guid sub) =>
        Ok<CityView>(await Call(sub, c => c.Open(new(Guid.NewGuid(), sub), default)));

    private async Task<CityView> Me(Guid sub) => Ok<CityView>(await Call(sub, c => c.Me(default)));

    private async Task<CityListing[]> Market(Guid sub) =>
        Ok<CityListing[]>(await Call(sub, c => c.Market(default)));

    private Task<IActionResult> Trade(CityMarketRequest command) => Call(command.Subject, c => c.Trade(command, default));

    private static CityMarketRequest Bid(CityView player, CityListing listing) =>
        new(Guid.NewGuid(), player.Subject, player.State.Revision, "buy", Price: listing.Price, ListingId: listing.Id);

    private Task<IActionResult> Social(CityView a, CityView b, string kind, int id = 0) =>
        Call(a.Subject, c => c.Social(new(Guid.NewGuid(), a.Subject, a.State.Revision, kind, b.CityId, id), default));

    private static T Ok<T>(IActionResult result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 4, 22, 59, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LUP_CITY_TEST_POSTGRES")))
                Skip = "Set LUP_CITY_TEST_POSTGRES to run against a migrated local _qa database.";
        }
    }
}
