namespace Mercantec.Tech.Contracts;

public static class DailyGameIds
{
    public const string Word = "dagens-ord";
    public const string Numbers = "taljagt";
    public const string Route = "dagens-rute";
}

public static class DailyGameHosts
{
    public const string Route = "lupp";

    public static IReadOnlyList<string> Word { get; } =
        Array.AsReadOnly(new[] { "lupp", "vatson", "gummianden", "raymond", "bilbo", "chameleon",
            "whale", "bee", "bat", "beaver", "fox" });

    public static IReadOnlyList<string> Numbers { get; } = Array.AsReadOnly(new[] { "bilbo", "chameleon" });
}

public enum DailyGameStatus { Playing, Won, Lost }

public sealed record DailyRouteCountry(string Code, string Name, IReadOnlyList<string> Borders);
public sealed record DailyRouteOption(string Code, string Name);
public sealed record DailyRouteGuess(string FromCode, string CountryCode, bool IsNeighbor);

public sealed record DailyRouteDay(string RegionId, string RegionName, string StartCode, string GoalCode,
    IReadOnlyList<DailyRouteCountry> Countries, IReadOnlyList<DailyRouteOption>? Catalog = null);

public sealed record DailyGameDay(
    DateOnly Date, DateTimeOffset NextRoundAt, string HostSlug, string Theme,
    string? Clue = null, IReadOnlyList<int>? Tiles = null, int? Target = null,
    string? WordPattern = null, DailyRouteDay? Route = null);

public sealed record DailyGameRound(
    DailyGameDay Day, int Version, DailyGameStatus Status, int Streak, int BestStreak,
    IReadOnlyList<string> Guesses, IReadOnlyList<string> Hints,
    string? Answer = null, string? Explanation = null, string? Example = null,
    int? Value = null, int? Distance = null, int? Score = null,
    string? Expression = null, string? Error = null, IReadOnlyList<string>? RoutePath = null,
    int? ShortestCrossings = null, IReadOnlyList<DailyRouteGuess>? RouteGuesses = null,
    IReadOnlyList<string>? RevealedCodes = null, int? ExtraGuesses = null);

public sealed record DailyGameMove(DateOnly Date, int Version, Guid RequestId, string? Word = null,
    IReadOnlyList<string>? Tokens = null, string? CountryCode = null);
