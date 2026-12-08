namespace Mercantec.Tech.Contracts;

public sealed record EasterEggKind(string Id, string Name, int Points);
public sealed record EasterEncounter(Guid Id, string Rarity, string Name, int Points, DateTimeOffset ExpiresAt);
public sealed record EasterSpawn(EasterEncounter? Egg, DateTimeOffset RetryAt);
public sealed record EasterEggCount(string Rarity, int Count);
public sealed record EasterHuntEntry(int Rank, string DisplayName, int Points, int Eggs, bool IsMe)
{
    public IReadOnlyList<EasterEggCount> EggCounts { get; init; } = [];
}

public sealed record EasterHuntSummary(string Month, string MonthLabel, int Points, int Eggs,
    int? Rank, bool NeedsProfileName, IReadOnlyList<EasterHuntEntry> Leaders,
    string PreviousMonthLabel, IReadOnlyList<EasterHuntEntry> PreviousWinners)
{
    public IReadOnlyList<EasterEggCount> EggCounts { get; init; } = [];
    public int GlobalEggs { get; init; }
    public IReadOnlyList<EasterEggCount> GlobalEggCounts { get; init; } = [];
}

public sealed record EasterClaim(Guid EncounterId, string Rarity, int Points, bool AlreadyCollected,
    EasterHuntSummary Summary);

public static class EasterHuntRules
{
    public static IReadOnlyList<EasterEggKind> Kinds { get; } =
    [new("common", "Almindeligt æg", 1), new("rare", "Sjældent æg", 3),
        new("epic", "Episk æg", 8), new("golden", "Gyldent æg", 20)];
}
