namespace Mercantec.Tech.Contracts.City;

public sealed record CityMilestone(string Name, long Value, long Target)
{
    public bool Complete => Value >= Target;
}

public static partial class CityRules
{
    private static readonly TimeZoneInfo Copenhagen = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");

    public static CityState Create(DateTimeOffset now)
    {
        var city = new CityState
        {
            CalculatedAt = now.ToUniversalTime(),
            ActiveUntil = now.ToUniversalTime().AddHours(24),
            Week = CurrentWeek(now)
        };
        Populate(city, 0);
        return city;
    }

    private static void Populate(CityState city, int district)
    {
        int start = district * CityCatalog.Columns;
        for (int i = 0; i < 3; i++)
            city.Buildings.Add(new CityBuilding(district * 3 + i) { X = start + 1 + 4 * i, Y = 2 });
        for (int x = 0; x < CityCatalog.Columns; x++)
            city.Tiles.Add(new(start + x, 4, "road"));

        city.Tiles.AddRange([
            new(start, 1, "tree"), new(start + 1, 0, "tree"), new(start + 8, 1, "flower"),
            new(start + 11, 0, "tree"), new(start + 1, 6, "flower"), new(start + 10, 7, "tree"),
            new(start + 4, 5, "road"), new(start + 4, 6, "road"), new(start + 5, 6, "flower")
        ]);
    }

    private static DateOnly LocalDate(DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Copenhagen).DateTime);

    private static DateOnly Monday(DateTimeOffset now)
    {
        var date = LocalDate(now);
        return date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
    }

    private static int DateKey(DateOnly day) => day.Year * 10000 + day.Month * 100 + day.Day;
    public static int Today(DateTimeOffset now) => DateKey(LocalDate(now));
    public static int CurrentWeek(DateTimeOffset now) => DateKey(Monday(now));

    public static int BonusesLeft(CityState state, DateTimeOffset now)
    {
        int used = state.BonusDay == Today(now) ? state.BonusesToday : 0;
        return Math.Max(0, 3 - Math.Max(used, state.Buildings.Count(b => b.BonusTicks > 0)));
    }

    public static string? GiveBonus(CityState state, int id, DateTimeOffset now)
    {
        if ((uint)id >= state.Buildings.Count) return "Bygningen findes ikke.";
        Advance(state, now);
        var building = state.Buildings[id];
        int day = Today(state.CalculatedAt);
        if (building.BonusTicks > 0) return "Bygningen har allerede en bonus.";
        if (state.BonusDay == day && state.BonusesToday >= 3) return "Byen har fået sine tre bonusser i dag.";
        if (state.Buildings.Count(b => b.BonusTicks > 0) >= 3) return "Byen har allerede tre aktive eller ventende bonusser.";
        state.BonusesToday = state.BonusDay == day ? state.BonusesToday + 1 : 1;
        state.BonusDay = day;
        building.BonusTicks = TimeSpan.TicksPerHour;
        return null;
    }

    public static bool IsItem(int id) => id is >= 0 and < CityCatalog.Count && id % 3 != 2;

    public static int Capacity(CityState state, int id)
    {
        if (!IsItem(id) || id >= state.Buildings.Count) return 0;
        int size = 40 * state.Buildings[id].Level;
        return id == 7 && state.Buildings[8].Hired ? size * 2 : size;
    }

    public static bool CanReceive(CityState state, int id, int amount) =>
        IsItem(id) && amount > 0 && amount <= Capacity(state, id) - state.Inventory[id] - state.Reserved[id];

    public static int Size(CityState state) => state.Buildings.Sum(b => b.Level);

    public static IReadOnlyList<CityMilestone> Achievements(CityState state)
    {
        var result = new List<CityMilestone>();
        for (int i = 0; i < state.Districts; i++)
        {
            int id = i * 3;
            result.Add(new("Første salg", state.Produced[id + 2], 1));
            result.Add(new("Alle ansat", state.Buildings.Count(b => b.Id / 3 == i && b.Hired), 3));
            // Keep the original four achievements for existing cities.
            result.Add(new("Første ordre", state.Produced[id + 1], CityCatalog.Districts[i].FirstOrder));
            var sites = state.Buildings.Skip(id).Take(3);
            result.Add(new("Samlet niveau", sites.Sum(b => b.Level), 15));
            result.Add(new("På niveau 25", sites.Count(b => b.Level >= 25), 3));
            result.Add(new("På niveau 50", sites.Count(b => b.Level == CityCatalog.MaxLevel), 3));
            result.Add(new("Storordre", state.Produced[id + 1], CityCatalog.ProductionGoal(i)));
        }
        return result;
    }

    public static int Milestones(CityState state) => Achievements(state).Count(m => m.Complete);

    public static string? UnlockError(CityState state)
    {
        if (state.Districts == CityCatalog.Districts.Count) return "Alle kvarterer er åbne.";
        var next = CityCatalog.Districts[state.Districts];
        var id = state.Districts * 3 - 2;
        if (state.Buildings.Any(b => !b.Hired)) return "Ansæt alle tre figurer i dit nyeste kvarter.";
        if (state.Produced[id] < next.RequiredProduction)
            return $"Producér endnu {next.RequiredProduction - state.Produced[id]} {CityCatalog.Buildings[id].Item}.";
        return state.Coins < next.Cost ? "Du mangler bymønter til næste kvarter." : null;
    }

    public static int TileCost(string kind) => kind switch
    {
        "move" or "remove" or "road" => 0, "tree" => 8, "flower" => 4, "fountain" => 35, _ => -1
    };

    public static string? PlacementError(CityState state, CityAction action)
    {
        int cost = TileCost(action.Kind);
        if (cost < 0) return "Ugyldig byggehandling.";
        bool move = action.Kind == "move";
        if (move && (uint)action.Id >= state.Buildings.Count) return "Bygningen findes ikke.";
        int width = move ? CityCatalog.Width : 1, height = move ? CityCatalog.Height : 1;
        int x = action.X, y = action.Y;
        if (x < 0 || y < 0 || x > state.Districts * CityCatalog.Columns - width || y > CityCatalog.Rows - height)
            return "Vælg en plads inden for byen.";
        if (state.Buildings.Any(b => (!move || b.Id != action.Id)
            && b.X < x + width && b.X + CityCatalog.Width > x
            && b.Y < y + height && b.Y + CityCatalog.Height > y))
            return "Her står allerede en bygning.";
        bool occupied = state.Tiles.Any(t => t.X >= x && t.X < x + width && t.Y >= y && t.Y < y + height);
        if (action.Kind == "remove") return occupied ? null : "Vælg en vej eller dekoration at fjerne.";
        if (occupied) return "Fjern vejen eller dekorationen først.";
        return state.Coins < cost ? "Du mangler bymønter." : null;
    }

    public static bool HasRoad(CityState state, int id)
    {
        if ((uint)id >= state.Buildings.Count) return false;
        var b = state.Buildings[id];
        return state.Tiles.Any(t => t.Kind == "road" &&
            ((t.X == b.X - 1 || t.X == b.X + CityCatalog.Width) && t.Y >= b.Y && t.Y < b.Y + CityCatalog.Height
             || (t.Y == b.Y - 1 || t.Y == b.Y + CityCatalog.Height) && t.X >= b.X && t.X < b.X + CityCatalog.Width));
    }

    public static long UpgradeCost(CityState state, int id, int levels = 1)
    {
        int level = state.Buildings[id].Level;
        if (levels < 1 || levels > CityCatalog.MaxLevel - level) return 0;
        // Sum the individual cubic prices in constant time, including for a bulk purchase.
        static long Cubes(long n) { long triangle = n * (n + 1) / 2; return triangle * triangle; }
        return 2L * CityCatalog.Buildings[id].HireCost * levels +
            CityCatalog.Districts[id / 3].UpgradeFactor * (Cubes(level + levels - 1) - Cubes(level - 1));
    }

    public static void Activate(CityState state, DateTimeOffset now)
    {
        Advance(state, now);
        state.ActiveUntil = state.CalculatedAt.AddHours(24);
    }

    // Only successful owner actions renew the production window. First settle the old rates.
    public static string? Apply(CityState state, CityAction action, DateTimeOffset now)
    {
        Advance(state, now);
        int id = action.Id;
        switch (action.Kind)
        {
            case "work":
            case "upgrade":
            case "hire":
                if ((uint)id >= state.Buildings.Count) return "Bygningen findes ikke.";
                var building = state.Buildings[id];
                if (action.Kind == "work")
                {
                    if (building.Hired) return "Bygningen arbejder automatisk.";
                    if (building.NextManualAt > state.CalculatedAt) return "Vent et øjeblik, inden du arbejder igen.";
                    if (Blocked(state, id) is { } stop) return stop;
                    ManualWork(state, building);
                }
                else if (action.Kind == "hire")
                {
                    if (building.Hired) return "Figuren er allerede ansat.";
                    int price = CityCatalog.Buildings[id].HireCost;
                    if (state.Coins < price) return "Du mangler bymønter til ansættelsen.";
                    state.Coins -= price;
                    building.Hired = true;
                }
                else
                {
                    if (building.Level >= CityCatalog.MaxLevel) return "Bygningen er fuldt opgraderet.";
                    long cost = UpgradeCost(state, id, action.Levels);
                    if (cost <= 0) return "Vælg et gyldigt antal niveauer.";
                    if (state.Coins < cost) return "Du mangler bymønter til opgraderingen.";
                    state.Coins -= cost;
                    building.Level += action.Levels;
                }
                break;
            case "unlock":
                if (UnlockError(state) is { } reason) return reason;
                state.Coins -= CityCatalog.Districts[state.Districts].Cost;
                Populate(state, state.Districts);
                state.Districts++;
                break;
            default:
                if (PlacementError(state, action) is { } error) return error;
                if (action.Kind == "move")
                {
                    state.Buildings[id].X = action.X;
                    state.Buildings[id].Y = action.Y;
                }
                else if (action.Kind == "remove")
                    state.Tiles.RemoveAll(t => t.X == action.X && t.Y == action.Y);
                else
                {
                    state.Coins -= TileCost(action.Kind);
                    state.Tiles.Add(new(action.X, action.Y, action.Kind));
                }
                break;
        }
        state.ActiveUntil = state.CalculatedAt.AddHours(24);
        return null;
    }
}
