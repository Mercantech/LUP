namespace Mercantec.Tech.Contracts.City;

public sealed record CityAction(string Kind, int Id = 0, int X = 0, int Y = 0, int Levels = 1);
public sealed record CityTile(int X, int Y, string Kind);

public sealed record CityBuilding(int Id)
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Level { get; set; } = 1;
    public bool Hired { get; set; }
    public long BonusTicks { get; set; }
    public long WorkUnits { get; set; }
    public DateTimeOffset NextManualAt { get; set; }
}

// The server owns this state. Clients can project a snapshot for display using Copy() and Advance().
public sealed class CityState
{
    public long Revision { get; set; }
    public int Districts { get; set; } = 1;
    public long Coins { get; set; }
    public long TotalEarned { get; set; }
    // Incoming gifts and trades settle production too. Only the owner resets these counters.
    public long SeenEarned { get; set; }
    public long SeenMade { get; set; }
    public long SeenSold { get; set; }
    public DateTimeOffset CalculatedAt { get; set; }
    public DateTimeOffset ActiveUntil { get; set; }
    public int Week { get; set; }
    public long WeekProduction { get; set; }
    public int BonusDay { get; set; }
    public int BonusesToday { get; set; }
    public int[] Inventory { get; set; } = new int[CityCatalog.Count];
    public int[] Reserved { get; set; } = new int[CityCatalog.Count];
    public long[] Produced { get; set; } = new long[CityCatalog.Count];
    public List<CityBuilding> Buildings { get; set; } = [];
    public List<CityTile> Tiles { get; set; } = [];

    public CityState Copy()
    {
        var copy = (CityState)MemberwiseClone();
        copy.Inventory = [.. Inventory];
        copy.Reserved = [.. Reserved];
        copy.Produced = [.. Produced];
        copy.Buildings = Buildings.Select(b => b with { }).ToList();
        copy.Tiles = [.. Tiles];
        return copy;
    }
}
