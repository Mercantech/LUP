using System.Text.Json;
using Mercantec.Tech.Contracts.City;

namespace Mercantec.Tech.Web.Tests;

public sealed class CityRulesTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 18, 14, 0, 0, TimeSpan.Zero);

    private static void Run(CityState city, CityAction action) =>
        Assert.Null(CityRules.Apply(city, action, city.CalculatedAt));

    private static CityState Automated(int districts = 1)
    {
        var city = CityRules.Create(Start);
        for (int i = 0; i < 14; i++)
        {
            Run(city, new("work", 0));
            Run(city, new("work", 1));
            Run(city, new("work", 2));
            CityRules.Advance(city, city.CalculatedAt.AddSeconds(1));
        }
        Assert.Equal(168, city.Coins);
        for (int i = 0; i < districts; i++)
        {
            if (i > 0)
            {
                CityRules.Activate(city, city.CalculatedAt.AddDays(1));
                Run(city, new("unlock"));
            }
            for (int id = i * 3; id < (i + 1) * 3; id++)
                Run(city, new("hire", id));
        }
        return city;
    }

    [Fact]
    public void A_new_city_can_afford_every_district_and_hire_all_twelve_without_learning_or_trade()
    {
        var city = Automated(4);
        Assert.Equal(4, city.Districts);
        Assert.Equal(12, city.Buildings.Count);
        Assert.All(city.Buildings, b => Assert.True(b.Hired));
        Assert.Equal(12, CityCatalog.Buildings.Select(b => b.Avatar).Distinct().Count());
        Assert.NotNull(CityRules.UnlockError(city));
        CityRules.Advance(city, city.CalculatedAt.AddHours(2));
        Assert.All(city.Produced, quantity => Assert.True(quantity > 0));
        Assert.True(CityRules.Milestones(city) >= 11);
        Assert.True(CityRules.ProductionRate(city) > 0);
        Assert.True(CityRules.CoinsPerHour(city) > 0);
        Assert.Null(CityRules.PlacementError(city, new("move", 0, 40, 0)));
        Run(city, new("move", 0, 40, 0));
        Assert.Equal(40, city.Buildings[0].X);
    }

    [Fact]
    public void Each_hired_figure_delivers_its_catalog_ability_at_the_end_of_one_cycle()
    {
        var full = Automated(4);
        foreach (var b in full.Buildings)
        {
            b.Hired = false;
            b.WorkUnits = 0;
        }
        full.Tiles.Clear();
        Array.Clear(full.Produced);
        Array.Clear(full.Inventory);
        int[] needs = [0, 3, 2, 0, 3, 1, 0, 2, 1, 0, 3, 4];
        int[] creates = [4, 2, 2, 5, 1, 1, 6, 1, 1, 8, 3, 4];
        for (int id = 0; id < CityCatalog.Count; id++)
        {
            var city = full.Copy();
            if (id % 3 != 0) city.Inventory[id - 1] = needs[id];
            Run(city, new("hire", id));
            long balance = city.Coins;
            long duration = id == 4 ? 11_200 * TimeSpan.TicksPerMillisecond
                : CityCatalog.Buildings[id].Seconds * TimeSpan.TicksPerSecond;
            CityRules.Advance(city, city.CalculatedAt.AddTicks(duration - 1));
            Assert.Equal(0, city.Produced[id]);
            CityRules.Advance(city, city.CalculatedAt.AddTicks(1));
            Assert.Equal(creates[id], city.Produced[id]);
            if (id % 3 != 0) Assert.Equal(0, city.Inventory[id - 1]);
            if (id == 5) Assert.Equal(75, city.Coins - balance);
            if (id == 8) Assert.Equal(80, CityRules.Capacity(city, 7));
        }
    }

    [Fact]
    public void Sales_hiring_and_expansion_require_actual_stock_money_and_local_production()
    {
        var city = CityRules.Create(Start);
        Assert.NotNull(CityRules.Apply(city, new("work", 1), Start));
        Assert.NotNull(CityRules.Apply(city, new("work", 2), Start));
        Assert.NotNull(CityRules.Apply(city, new("hire", 1), Start));
        Run(city, new("work", 0));
        Assert.NotNull(CityRules.Apply(city, new("work", 0), Start));
        Run(city, new("work", 1));
        Run(city, new("work", 2));
        Assert.Equal(12, city.Coins);
        Assert.Equal(1, city.Inventory[0]);
        Assert.Equal(0, city.Inventory[1]);

        city.Coins = 20_000;
        for (int i = 0; i < 3; i++) Run(city, new("hire", i));
        long coins = city.Coins;
        Assert.NotNull(CityRules.Apply(city, new("hire", 1), Start));
        Assert.NotNull(CityRules.Apply(city, new("work", 1), Start));
        Assert.NotNull(CityRules.Apply(city, new("unlock"), Start));
        Assert.Equal(coins, city.Coins);
        Assert.Equal(1, city.Districts);
        Assert.Equal(1, city.Produced[1]);
    }

    [Fact]
    public void A_projection_cannot_extend_the_deadline_and_equal_timestamps_cannot_award_twice()
    {
        var city = Automated();
        var copy = city.Copy();
        var limit = city.ActiveUntil;
        CityRules.Advance(copy, limit);
        Assert.Equal(0, city.Coins);
        Assert.True(copy.Coins > 0);
        CityRules.Advance(city, limit.AddDays(1));
        Assert.Equal(copy.Coins, city.Coins);
        Assert.Equal(copy.Inventory, city.Inventory);
        Assert.Equal(copy.Produced, city.Produced);
        Assert.Equal(limit, city.ActiveUntil);
        CityRules.Activate(city, limit.AddDays(2));
        Assert.Equal(copy.Coins, city.Coins);
        Assert.Equal(limit.AddDays(3), city.ActiveUntil);
        CityRules.Advance(city, limit.AddDays(2).AddMinutes(1));
        Assert.True(city.Coins > copy.Coins);
    }

    [Fact]
    public void Offline_calculation_matches_small_steps_with_mixed_levels_week_change_and_a_saved_bonus()
    {
        var city = Automated(4);
        var now = city.CalculatedAt; // Monday
        CityRules.Activate(city, now.AddDays(6));
        foreach (var b in city.Buildings)
            for (int i = 0; i < b.Id % 5; i++)
                Run(city, new("upgrade", b.Id));
        foreach (int i in new[] { 0, 5, 10 }) Assert.Null(CityRules.GiveBonus(city, i, city.CalculatedAt));
        var fine = JsonSerializer.Deserialize<CityState>(JsonSerializer.Serialize(city))!;
        var end = city.ActiveUntil;
        for (var t = fine.CalculatedAt; t < end; t = t.AddSeconds(47)) CityRules.Advance(fine, t);
        CityRules.Advance(fine, end);
        CityRules.Advance(city, end);
        Assert.Equal(JsonSerializer.Serialize(fine), JsonSerializer.Serialize(city));
        Assert.All(city.Inventory.Select((amount, id) => (amount, id)), entry =>
            Assert.InRange(entry.amount, 0, CityRules.Capacity(city, entry.id)));
    }

    [Fact]
    public void A_bonus_waits_for_raw_material_space_and_the_owners_return()
    {
        var city = Automated();
        // Keep both suppliers and sales ahead of Bilbo while his extra speed is active.
        CityRules.Advance(city, city.CalculatedAt.AddHours(1));
        Run(city, new("upgrade", 0));
        Run(city, new("upgrade", 2));
        var stop = city.ActiveUntil;
        Assert.Null(CityRules.GiveBonus(city, 1, stop.AddMinutes(-15)));
        Assert.Equal(stop, city.ActiveUntil);
        CityRules.Advance(city, stop.AddDays(1));
        Assert.Equal(45 * TimeSpan.TicksPerMinute, city.Buildings[1].BonusTicks);
        CityRules.Activate(city, stop.AddDays(2));
        CityRules.Advance(city, city.CalculatedAt.AddMinutes(45));
        Assert.Equal(0, city.Buildings[1].BonusTicks);

        var kitchen = CityRules.Create(Start);
        kitchen.Buildings[1].Hired = true;
        Assert.Null(CityRules.GiveBonus(kitchen, 1, Start));
        CityRules.Advance(kitchen, Start.AddMinutes(2));
        Assert.Equal(TimeSpan.TicksPerHour, kitchen.Buildings[1].BonusTicks);
        kitchen.Inventory[0] = 3;
        kitchen.Reserved[1] = 39;
        Assert.False(CityRules.CanReceive(kitchen, 1, 2));
        Assert.True(CityRules.CanReceive(kitchen, 1, 1));
        CityRules.Advance(kitchen, Start.AddMinutes(3));
        Assert.Equal(TimeSpan.TicksPerHour, kitchen.Buildings[1].BonusTicks);
        kitchen.Reserved[1] = 0;
        CityRules.Advance(kitchen, Start.AddMinutes(4));
        Assert.Equal(2, kitchen.Inventory[1]);
        Assert.InRange(kitchen.Buildings[1].BonusTicks, TimeSpan.TicksPerHour - 5 * TimeSpan.TicksPerSecond,
            TimeSpan.TicksPerHour - 4 * TimeSpan.TicksPerSecond);
    }

    [Theory]
    [InlineData(12, 20, 23)]
    [InlineData(6, 21, 22)]
    public void The_Danish_calendar_controls_the_week_boundary_and_daily_bonus_quota(int month, int day, int utcHour)
    {
        var boundary = new DateTimeOffset(2026, month, day, utcHour, 0, 0, TimeSpan.Zero);
        var city = CityRules.Create(boundary.AddSeconds(-8));
        city.Tiles.Clear();
        city.Buildings[0].Hired = true;
        city.WeekProduction = 100;
        CityRules.Advance(city, boundary.AddTicks(-1));
        Assert.Equal(100, city.WeekProduction);
        CityRules.Advance(city, boundary);
        Assert.Equal(8, city.WeekProduction);
        Assert.Equal(CityRules.Today(boundary), city.Week);

        var social = CityRules.Create(boundary.AddHours(-2));
        for (int i = 0; i < 3; i++) Assert.Null(CityRules.GiveBonus(social, i, social.CalculatedAt));
        Assert.NotNull(CityRules.GiveBonus(social, 0, social.CalculatedAt));
        Assert.Equal(3, social.BonusesToday);
        Assert.Equal(0, CityRules.BonusesLeft(social, boundary));
        social.Buildings[0].BonusTicks = 0;
        Assert.Equal(0, CityRules.BonusesLeft(social, boundary.AddTicks(-1)));
        Assert.Equal(1, CityRules.BonusesLeft(social, boundary));
        Assert.Null(CityRules.GiveBonus(social, 0, boundary));
        Assert.Equal(1, social.BonusesToday);
    }

    [Fact]
    public void A_road_is_optional_and_changing_it_preserves_partial_work()
    {
        var city = CityRules.Create(Start);
        city.Buildings[0].Hired = true;
        Assert.True(CityRules.HasRoad(city, 0));
        double fast = CityRules.SecondsPerCycle(city, 0);
        CityRules.Advance(city, Start.AddSeconds(2));
        Assert.Equal(.3, CityRules.Progress(city, 0), 6);
        for (int x = 1; x <= 3; x++) Run(city, new("remove", X: x, Y: 4));
        Assert.False(CityRules.HasRoad(city, 0));
        Assert.Equal(fast * 1.2, CityRules.SecondsPerCycle(city, 0), 6);
        Assert.Equal(.3, CityRules.Progress(city, 0), 6);
        CityRules.Advance(city, Start.AddSeconds(8));
        Assert.Equal(4, city.Inventory[0]);
        Run(city, new("road", X: 1, Y: 4));
        Assert.True(CityRules.HasRoad(city, 0));
    }

    [Fact]
    public void Invalid_builds_and_overflows_do_not_charge_or_mutate_the_city()
    {
        var city = CityRules.Create(Start);
        city.Coins = 40;
        string original = JsonSerializer.Serialize(city);
        CityAction[] invalid =
        [
            new("move", 0, 5, 2), new("move", 1, 10, 0), new("move", 1, -1, 0), new("tree", X: 3, Y: 4),
            new("flower", X: int.MaxValue), new("fountain", Y: -1), new("remove", X: 6, Y: 5),
            new("work", -1), new("hire", 3), new("upgrade", int.MaxValue), new("unknown")
        ];
        foreach (var action in invalid) Assert.NotNull(CityRules.Apply(city, action, Start));
        Assert.Equal(original, JsonSerializer.Serialize(city));
        Assert.False(CityRules.CanReceive(city, int.MinValue, 1));
        Assert.False(CityRules.CanReceive(city, 0, int.MaxValue));
        Assert.False(CityRules.CanReceive(city, 2, 1));
        Assert.False(CityRules.CanReceive(city, 3, 1));
        Run(city, new("fountain", X: 6, Y: 5));
        Assert.Equal(5, city.Coins);
        Assert.NotNull(CityRules.Apply(city, new("tree", X: 6, Y: 6), Start));
        Assert.Equal(5, city.Coins);
    }
}
