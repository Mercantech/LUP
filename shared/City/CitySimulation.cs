namespace Mercantec.Tech.Contracts.City;

public static partial class CityRules
{
    // One base tick is 400 work units. Integer factors keep progress stable across saves,
    // including the instant a speed bonus expires or a road is removed mid-cycle.
    private const int BaseSpeed = 4 * 5 * 4 * 5;

    private readonly struct Station
    {
        public readonly CityBuilding Building;
        public readonly int Id;
        public readonly int Input;
        public readonly int Output;
        public readonly int Price;
        public readonly int AvailableCapacity;
        public readonly long Cycle;
        private readonly int _rate;

        public Station(CityState city, int id, int? previewLevel = null)
        {
            Building = city.Buildings[id];
            Id = id;
            bool hired = Building.Hired || previewLevel.HasValue;
            var spec = CityCatalog.Buildings[id];
            Input = id switch
            {
                1 => hired ? 3 : 2,
                4 => 3,
                7 => hired ? 2 : 3,
                10 => hired ? 3 : 1,
                _ => id % 3 == 2 ? 1 : 0
            };
            Output = id switch
            {
                0 => hired ? 4 : 3,
                1 or 2 => hired ? 2 : 1,
                3 => hired ? 5 : 3,
                6 => hired ? 6 : 4,
                9 => hired ? 8 : 5,
                10 => hired ? 3 : 1,
                11 => hired ? 4 : 1,
                _ => 1
            };
            Price = id == 5 && hired ? 75 : spec.UnitValue;
            AvailableCapacity = Capacity(city, id) - city.Reserved[id];
            Cycle = spec.Seconds * TimeSpan.TicksPerSecond * BaseSpeed;
            _rate = (3 + (previewLevel ?? Building.Level)) * (HasRoad(city, id) ? 6 : 5) * (id == 4 && hired ? 5 : 4);
        }

        public int NormalSpeed => _rate * 5;
        public int Speed => Building.BonusTicks > 0 ? _rate * 6 : NormalSpeed;
        public bool IsShop => Id % 3 == 2;

        public bool HasSupply(CityState city) => Input == 0 || city.Inventory[Id - 1] >= Input;
        public bool HasSpace(CityState city) => IsShop || city.Inventory[Id] + Output <= AvailableCapacity;

        public long NextEvent(CityState city)
        {
            if (!Building.Hired || !HasSupply(city) || !HasSpace(city)) return long.MaxValue;
            long time = (Cycle - Building.WorkUnits + Speed - 1) / Speed;
            return Building.BonusTicks > 0 ? Math.Min(Building.BonusTicks, time) : time;
        }

        public void Run(CityState city, long elapsed)
        {
            Building.WorkUnits += elapsed * Speed;
            Building.BonusTicks = Math.Max(0, Building.BonusTicks - elapsed);
            if (Building.WorkUnits < Cycle) return;
            Building.WorkUnits -= Cycle;
            Finish(city);
        }

        public void Finish(CityState city)
        {
            if (IsShop)
            {
                int sold = Math.Min(city.Inventory[Id - 1], Output);
                city.Inventory[Id - 1] -= sold;
                city.Produced[Id] += sold;
                city.Coins += sold * Price;
                city.TotalEarned += sold * Price;
            }
            else
            {
                if (Input > 0) city.Inventory[Id - 1] -= Input;
                city.Inventory[Id] += Output;
                city.Produced[Id] += Output;
                city.WeekProduction += Output * Price;
            }
        }
    }

    private static void ManualWork(CityState city, CityBuilding building)
    {
        var station = new Station(city, building.Id);
        // High levels accelerate automation without reducing a manual click to a few milliseconds.
        long cooldown = Math.Max(800 * TimeSpan.TicksPerMillisecond,
            TimeSpan.TicksPerSecond * BaseSpeed / station.Speed);
        station.Finish(city);
        building.NextManualAt = city.CalculatedAt.AddTicks(cooldown);
        building.BonusTicks = Math.Max(0, building.BonusTicks - cooldown);
    }

    public static double Progress(CityState state, int id)
    {
        var station = new Station(state, id);
        return (double)station.Building.WorkUnits / station.Cycle;
    }

    public static double SecondsPerCycle(CityState state, int id, int? previewLevel = null)
    {
        var station = new Station(state, id, previewLevel);
        return (double)station.Cycle / station.Speed / TimeSpan.TicksPerSecond;
    }

    public static string WorkDescription(CityState state, int id)
    {
        var s = new Station(state, id);
        string item = CityCatalog.Buildings[id].Item;
        if (s.Input == 0) return $"{s.Output} {item}";
        string ingredient = CityCatalog.Buildings[id - 1].Item;
        if (s.IsShop) return $"{s.Price} bymønter pr. stk. (op til {s.Output} ad gangen)";
        return $"{s.Input} {ingredient} → {s.Output} {item}";
    }

    public static string? Blocked(CityState state, int id)
    {
        var s = new Station(state, id);
        if (!s.HasSpace(state)) return $"Lageret mangler plads til {CityCatalog.Buildings[id].Item}.";
        if (!s.HasSupply(state)) return $"Mangler {CityCatalog.Buildings[id - 1].Item}.";
        return null;
    }

    public static string? Status(CityState state)
    {
        if (state.CalculatedAt >= state.ActiveUntil) return "Åbn byen for at starte produktionen igen.";
        foreach (var b in state.Buildings)
            if (b.Hired && Blocked(state, b.Id) is { } problem)
                return $"{CityCatalog.Buildings[b.Id].Name} – {problem}";
        return null;
    }

    // Nominal capacity with ordinary supplies, distinct from actual weekly output.
    private static long HourlyRate(CityState state, bool sales)
    {
        long rate = 0;
        foreach (var b in state.Buildings)
        {
            if (!b.Hired || (b.Id % 3 == 2) != sales) continue;
            var station = new Station(state, b.Id);
            // Ranking measures permanent capacity. Temporary help counts through actual weekly output.
            int speed = sales ? station.Speed : station.NormalSpeed;
            rate += (long)station.Price * station.Output * TimeSpan.TicksPerHour * speed / station.Cycle;
        }
        return rate;
    }

    public static long CoinsPerHour(CityState state) => HourlyRate(state, true);
    public static long ProductionRate(CityState state) => HourlyRate(state, false);

    public static void Advance(CityState state, DateTimeOffset now)
    {
        now = now.ToUniversalTime();
        if (now <= state.CalculatedAt) return;
        var end = now < state.ActiveUntil ? now : state.ActiveUntil;
        var from = state.CalculatedAt;
        var monday = Monday(now);
        int week = DateKey(monday);

        if (state.Week != week)
        {
            // A completion exactly at local midnight belongs to the new week.
            var midnight = monday.ToDateTime(TimeOnly.MinValue);
            var prior = new DateTimeOffset(midnight, Copenhagen.GetUtcOffset(midnight)).AddTicks(-1);
            if (prior > from)
            {
                Simulate(state, ((prior < end ? prior : end) - from).Ticks);
                from = prior;
            }
            state.Week = week;
            state.WeekProduction = 0;
        }

        Simulate(state, (end - from).Ticks);
        state.CalculatedAt = now;
    }

    // With no external actions, a chain that returns to the same inventories, work fractions
    // and bonus balance will repeat exactly. Keep one checkpoint at exponentially wider
    // intervals to batch the steady part of a long absence without retaining an event log.
    private readonly struct Checkpoint(CityState city, int id, long remaining)
    {
        private readonly long _time = remaining;
        private readonly int _raw = city.Inventory[id], _goods = city.Inventory[id + 1];
        private readonly long _source = city.Buildings[id].WorkUnits;
        private readonly long _workshop = city.Buildings[id + 1].WorkUnits;
        private readonly long _shop = city.Buildings[id + 2].WorkUnits;
        private readonly long _bonus = BonusBalance(city, id);
        private readonly long _harvested = city.Produced[id], _made = city.Produced[id + 1], _sold = city.Produced[id + 2];
        private readonly long _earned = city.TotalEarned, _weekly = city.WeekProduction;

        private static long BonusBalance(CityState state, int i) =>
            state.Buildings[i].BonusTicks + state.Buildings[i + 1].BonusTicks + state.Buildings[i + 2].BonusTicks;

        public long SkipCycles(CityState state, int i, long left)
        {
            long period = _time - left;
            if (period > left || _raw != state.Inventory[i] || _goods != state.Inventory[i + 1]
                || _source != state.Buildings[i].WorkUnits || _workshop != state.Buildings[i + 1].WorkUnits
                || _shop != state.Buildings[i + 2].WorkUnits || _bonus != BonusBalance(state, i))
                return left;
            long repetitions = left / period;
            state.Produced[i] += repetitions * (state.Produced[i] - _harvested);
            state.Produced[i + 1] += repetitions * (state.Produced[i + 1] - _made);
            state.Produced[i + 2] += repetitions * (state.Produced[i + 2] - _sold);
            state.WeekProduction += repetitions * (state.WeekProduction - _weekly);
            long earned = repetitions * (state.TotalEarned - _earned);
            state.Coins += earned;
            state.TotalEarned += earned;
            return left % period;
        }
    }

    private static void Simulate(CityState city, long ticks)
    {
        if (ticks <= 0) return;
        for (int id = 0; id < city.Buildings.Count; id += 3)
        {
            if (!city.Buildings[id].Hired && !city.Buildings[id + 1].Hired && !city.Buildings[id + 2].Hired)
                continue;
            var source = new Station(city, id);
            var workshop = new Station(city, id + 1);
            var shop = new Station(city, id + 2);

            // Jump between completed batches and bonus expiries. A blocked station consumes
            // neither progress nor bonus time. Settle simultaneous completions downstream first.
            long remaining = ticks;
            int events = 0;
            var checkpoint = new Checkpoint(city, id, ticks);
            while (remaining > 0)
            {
                long a = source.NextEvent(city), b = workshop.NextEvent(city), c = shop.NextEvent(city);
                long next = Math.Min(a, Math.Min(b, c));
                if (next == long.MaxValue) break;
                long elapsed = Math.Min(next, remaining);
                if (c != long.MaxValue) shop.Run(city, elapsed);
                if (b != long.MaxValue) workshop.Run(city, elapsed);
                if (a != long.MaxValue) source.Run(city, elapsed);
                remaining -= elapsed;
                if (remaining > TimeSpan.TicksPerMinute)
                {
                    remaining = checkpoint.SkipCycles(city, id, remaining);
                    if (int.IsPow2(++events)) checkpoint = new Checkpoint(city, id, remaining);
                }
            }
        }
    }
}
