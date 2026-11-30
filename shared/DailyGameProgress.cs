namespace Mercantec.Tech.Contracts;

public static class DailyGameProgressCatalog
{
    public const string Wordle = "wordle";

    private static readonly Dictionary<int, string> BadgeTiers = new()
    {
        [100] = "Lille",
        [250] = "Mellem",
        [365] = "Stor",
        [500] = "Mega",
        [1000] = "Ultra mega"
    };

    public static IReadOnlyList<int> BadgeMilestones { get; } = Array.AsReadOnly(BadgeTiers.Keys.Order().ToArray());
    public static string BadgeTierName(int days) => BadgeTiers[days];
    public static string BadgeArtPath(string game, int days) => FormattableString.Invariant($"/images/badges/daily/{game}-{days}.webp");

    public static string BadgeId(string game, int days) => FormattableString.Invariant($"{game}-{days}-dage");

    public static int? NextBadge(int bestStreak)
    {
        foreach (var days in BadgeMilestones)
            if (days > bestStreak) return days;
        return null;
    }

    public static IReadOnlyList<DailyGameProgressDefinition> Games { get; } = Array.AsReadOnly<DailyGameProgressDefinition>(
    [
        new(Wordle, "Dagens Wordle", "Du får 60 point ved første rigtige gæt og 10 færre for hvert ekstra forsøg. En runde uden løsning giver 0 point.", "keyboard"),
        new(DailyGameIds.Word, "Dagens ord", "Du får 60 point ved første rigtige gæt. Hvert ekstra gæt koster 20 point, og hver åbnet ledetråd koster 5. En runde uden løsning giver 0 point.", "book"),
        new(DailyGameIds.Numbers, "Taljagt", "Du får 100 point for at ramme måltallet. For hvert tal, du er fra målet, trækkes ét point. Du får mindst 0 point.", "target"),
        new(DailyGameIds.Route, "Dagens rute", "Den korteste forbindelse giver 100 point. Hvert ekstra grænsekryds i forbindelsen koster ét point, og en gennemført runde giver mindst 1 point. Ekstra gæt er de forskellige lande, du har gættet uden for din færdige forbindelse.", "map")
    ]);

    public static DailyGameProgressDefinition? Find(string? id) => Games.FirstOrDefault(game => game.Id == id);
}

public sealed record DailyGameProgressDefinition(string Id, string Title, string ScoreDescription, string Icon);

public enum DailyGameDayStatus { NotStarted, Playing, Completed }

public sealed record DailyGamesOverview(DateOnly Date, IReadOnlyList<DailyGameOverview> Games)
{
    public DateTimeOffset NextRoundAt { get; init; }
}

public sealed record DailyGameOverview(string Game, DailyGameDayStatus Status, int Streak, int BestStreak, int Completed);

public static class DailyGameScoring
{
    public static int Numbers(int distance) => Math.Max(0, 100 - distance);
    public static int Route(int crossings, int shortest) => Math.Max(1, 100 - Math.Max(0, crossings - shortest));
}

public sealed record DailyHistory(IReadOnlyList<DailyHistoryEntry> Entries, int Completed, int Wins,
    int Streak, int BestStreak, int Page, bool HasMore)
{
    public DateOnly AsOf { get; init; }
    public DailyGameDayStatus DayStatus { get; init; }
    public DateTimeOffset NextRoundAt { get; init; }
}

public sealed record DailyHistoryEntry(DateOnly Date, bool Won, int Score, int? Attempts, int? Hints, int? Distance,
    int? Crossings = null, int? ExtraGuesses = null);

public sealed record DailyLeaderboard(DateOnly From, DateOnly To, IReadOnlyList<DailyLeaderboardEntry> Entries,
    DailyLeaderboardEntry? Own);

public sealed record DailyLeaderboardEntry(int Rank, string Name, int Score, int Played, int Wins, bool IsMe,
    int? Crossings = null, int? ExtraGuesses = null);

public sealed record DailyRankingSettings(bool Visible, string? DisplayName, IReadOnlyList<DailyRankingHold> Holds);

public sealed record DailyRankingHold(Guid Id, string Name);

public sealed record ChangeDailyRankingVisibility([property: System.Text.Json.Serialization.JsonRequired] bool Visible);
