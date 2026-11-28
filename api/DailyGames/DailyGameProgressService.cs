using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Api.Wordle;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.DailyGames;

/// <summary>Reads official results from each game's existing storage using the common history and ranking rules.</summary>
internal sealed class DailyGameProgressService(AppDbContext db)
{
    internal const string Wordle = DailyGameProgressCatalog.Wordle;
    private const int HistoryPageSize = 30;
    private const int RankLimit = 50;

    private static readonly IReadOnlyDictionary<string, Func<StoredPlay, DailyHistoryEntry>> Games =
        new Dictionary<string, Func<StoredPlay, DailyHistoryEntry>>(StringComparer.Ordinal)
        {
            [Wordle] = ScoreWordle,
            [DailyGameIds.Word] = ScoreWord,
            [DailyGameIds.Numbers] = ScoreNumbers,
            [DailyGameIds.Route] = ScoreRoute
        };

    internal static bool Supports(string game) => Games.ContainsKey(game);

    internal async Task<DailyGamesOverview> Overview(Guid subject, DateOnly today, CancellationToken ct)
    {
        var wordle = db.WordlePlays.AsNoTracking()
            .Where(play => play.UserSub == subject && play.Date <= today
                && (play.Status != WordleStatus.Playing || play.Date == today))
            .Select(play => new { Game = Wordle, play.Date, Finished = play.Status != WordleStatus.Playing });
        var daily = db.DailyGamePlays.AsNoTracking()
            .Where(play => play.UserSub == subject && play.Date <= today
                && (play.Status != DailyGameStatus.Playing || play.Date == today))
            .Select(play => new { play.Game, play.Date, Finished = play.Status != DailyGameStatus.Playing });

        var plays = await wordle.Concat(daily).OrderBy(play => play.Date).ToArrayAsync(ct);
        var byGame = plays.ToLookup(play => play.Game);
        var games = DailyGameProgressCatalog.Games.Select(game =>
        {
            var rounds = byGame[game.Id];
            var completed = rounds.Where(round => round.Finished).Select(round => round.Date).ToArray();
            var streak = WordleRules.Streaks(completed, today);
            var status = DayStatus(rounds.LastOrDefault(round => round.Date == today)?.Finished);
            return new DailyGameOverview(game.Id, status, streak.Current, streak.Best, completed.Length);
        }).ToArray();
        return new(today, games) { NextRoundAt = WordleRules.NextRound(today) };
    }

    internal async Task<DailyHistory> History(string game, Guid subject, DateOnly today, int page, CancellationToken ct)
    {
        var plays = Plays(game).Where(play => play.Subject == subject && play.Date <= today);
        var rounds = await plays.Where(play => play.Finished || play.Date == today)
            .Select(play => new { play.Date, play.Finished, play.Won })
            .OrderByDescending(play => play.Date).ToArrayAsync(ct);
        var completed = rounds.Where(play => play.Finished).ToArray();
        var streaks = WordleRules.Streaks(completed.Reverse().Select(play => play.Date), today);
        var offset = (page - 1) * HistoryPageSize;
        var dates = completed.Skip(offset).Take(HistoryPageSize).Select(play => play.Date).ToArray();
        var stored = dates.Length == 0 ? [] : await plays.Where(play => dates.Contains(play.Date))
            .OrderByDescending(play => play.Date).ToArrayAsync(ct);
        return new(stored.Select(Games[game]).ToArray(), completed.Length, completed.Count(play => play.Won),
            streaks.Current, streaks.Best, page, completed.Length > offset + dates.Length)
        {
            AsOf = today,
            DayStatus = DayStatus(rounds.FirstOrDefault(play => play.Date == today)?.Finished),
            NextRoundAt = WordleRules.NextRound(today)
        };
    }

    private static DailyGameDayStatus DayStatus(bool? finished) => finished switch
    {
        true => DailyGameDayStatus.Completed,
        false => DailyGameDayStatus.Playing,
        null => DailyGameDayStatus.NotStarted
    };

    internal async Task<DailyLeaderboard?> Leaderboard(string game, string period, Guid? holdId, ClaimsPrincipal user,
        Guid subject, DateOnly today, CancellationToken ct)
    {
        var (startDate, endDate) = Period(period, today);
        var preferences = db.DailyGameRankingPreferences.AsNoTracking();
        if (holdId is Guid hold)
        {
            if (!await new CourseAccess(db).CanAccessAsync(hold, user, ct))
                return null;

            preferences = preferences.Where(preference =>
                db.Memberships.Any(member => member.HoldId == hold && member.UserSub == preference.UserSub));
        }

        var rows = await (
            from play in Plays(game)
            join preference in preferences on play.Subject equals preference.UserSub
            join profile in db.ProfileNames.AsNoTracking() on preference.UserSub equals profile.UserSub
            where play.Finished && play.Date >= startDate && play.Date <= today && !profile.DisplayName.Contains("@")
            select new { Play = play, Name = profile.DisplayName })
            .ToArrayAsync(ct);
        var isRoute = game == DailyGameIds.Route;
        var rankByCrossings = isRoute && period == "day";
        var totals = rows.Select(row => new { row.Play.Subject, row.Name, Result = Games[game](row.Play) })
            .GroupBy(row => (row.Subject, row.Name))
            .Select(group => new
            {
                group.Key.Subject,
                group.Key.Name,
                Score = group.Sum(row => row.Result.Score),
                Crossings = rankByCrossings ? group.Single().Result.Crossings : null,
                ExtraGuesses = isRoute ? group.Sum(row => row.Result.ExtraGuesses) : null,
                Played = group.Count(),
                Wins = group.Count(row => row.Result.Won)
            })
            .OrderBy(row => row.Crossings ?? -row.Score)
            .ThenBy(row => row.ExtraGuesses)
            .ThenBy(row => row.Name, StringComparer.Create(CultureInfo.GetCultureInfo("da-DK"), ignoreCase: true))
            .ThenBy(row => row.Subject);

        var entries = new List<DailyLeaderboardEntry>(RankLimit);
        DailyLeaderboardEntry? own = null;
        (int Primary, int? ExtraGuesses)? previousResult = null;
        var rank = 0;
        var position = 0;
        foreach (var row in totals)
        {
            position++;
            var result = (row.Crossings ?? -row.Score, row.ExtraGuesses);
            if (result != previousResult) rank = position;
            previousResult = result;
            var entry = new DailyLeaderboardEntry(rank, row.Name, row.Score, row.Played, row.Wins,
                row.Subject == subject, row.Crossings, row.ExtraGuesses);
            if (entries.Count < RankLimit) entries.Add(entry);
            if (entry.IsMe) own = entry;
            if (entries.Count == RankLimit && own is not null) break;
        }
        return new(startDate, endDate, entries, own);
    }

    internal async Task<DailyRankingSettings> Settings(ClaimsPrincipal user, Guid subject, CancellationToken ct)
    {
        var name = await db.ProfileNames.AsNoTracking().Where(profile => profile.UserSub == subject)
            .Select(profile => profile.DisplayName).SingleOrDefaultAsync(ct);
        var visible = IsRankingName(name)
            && await db.DailyGameRankingPreferences.AsNoTracking().AnyAsync(row => row.UserSub == subject, ct);
        var holds = await new CourseAccess(db).AccessibleHolds(user).AsNoTracking()
            .OrderBy(hold => hold.Name).ThenBy(hold => hold.Id)
            .Select(hold => new DailyRankingHold(hold.Id, hold.Name)).ToArrayAsync(ct);
        return new(visible, IsRankingName(name) ? name : null, holds);
    }

    internal async Task<bool> SetVisibility(Guid subject, bool visible, CancellationToken ct)
    {
        if (!visible)
        {
            await db.DailyGameRankingPreferences.Where(row => row.UserSub == subject).ExecuteDeleteAsync(ct);
            return true;
        }

        // Read and insert together, so removing the profile cannot leave an orphaned preference.
        var written = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO daily_game_ranking_preferences ("UserSub")
            SELECT "UserSub" FROM profile_names WHERE "UserSub" = {subject} AND "DisplayName" NOT LIKE '%@%'
            ON CONFLICT ("UserSub") DO NOTHING
            """, ct);
        return written > 0 || await db.DailyGameRankingPreferences.AnyAsync(row => row.UserSub == subject
            && db.ProfileNames.Any(profile => profile.UserSub == subject && !profile.DisplayName.Contains("@")), ct);
    }

    internal static (DateOnly From, DateOnly To) Period(string period, DateOnly today)
    {
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        return period switch
        {
            "week" => (monday, monday.AddDays(6)),
            "month" => (new DateOnly(today.Year, today.Month, 1),
                new DateOnly(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month))),
            _ => (today, today)
        };
    }

    private static bool IsRankingName(string? name) => !string.IsNullOrWhiteSpace(name) && !name.Contains('@');

    private IQueryable<StoredPlay> Plays(string game)
    {
        if (game == Wordle)
            return db.WordlePlays.AsNoTracking()
                .Select(play => new StoredPlay
                {
                    Subject = play.UserSub, Date = play.Date, Won = play.Status == WordleStatus.Won,
                    Finished = play.Status != WordleStatus.Playing, Attempts = play.Attempts
                });

        var plays = db.DailyGamePlays.AsNoTracking().Where(play => play.Game == game);
        if (game != DailyGameIds.Numbers)
            return plays.Select(play => new StoredPlay
            {
                Subject = play.UserSub, Date = play.Date, Won = play.Status == DailyGameStatus.Won,
                Finished = play.Status != DailyGameStatus.Playing, State = play.StateJson
            });

        return from play in plays
            join puzzle in db.DailyGamePuzzles.AsNoTracking()
                on new { play.Game, play.Date } equals new { puzzle.Game, puzzle.Date }
            select new StoredPlay
            {
                Subject = play.UserSub, Date = play.Date, Won = play.Status == DailyGameStatus.Won,
                Finished = play.Status != DailyGameStatus.Playing, State = play.StateJson, Puzzle = puzzle.DataJson
            };
    }

    private static DailyHistoryEntry ScoreWordle(StoredPlay play)
    {
        var attempts = play.Attempts;
        return new(play.Date, play.Won, play.Won && attempts is >= 1 and <= 6 ? (7 - attempts.Value) * 10 : 0,
            attempts, null, null);
    }

    private static DailyHistoryEntry ScoreWord(StoredPlay play)
    {
        var state = ReadState(play.State);
        return new(play.Date, play.Won, play.Won ? Math.Max(0, (4 - state.Guesses.Count) * 20 - state.HintCount * 5) : 0,
            state.Guesses.Count, state.HintCount, null);
    }

    private static DailyHistoryEntry ScoreNumbers(StoredPlay play)
    {
        var state = ReadState(play.State);
        var target = JsonSerializer.Deserialize<DailyPuzzleData>(play.Puzzle!)?.Target;
        var distance = target is int goal && state.Value is int value ? Math.Abs(goal - value) : (int?)null;
        return new(play.Date, play.Won, distance is int delta ? DailyGameScoring.Numbers(delta) : 0, null, null, distance);
    }

    private static DailyHistoryEntry ScoreRoute(StoredPlay play)
    {
        var state = ReadState(play.State);
        var crossings = state.RoutePath!.Count - 1;
        return new(play.Date, play.Won, DailyGameScoring.Route(crossings, state.ShortestCrossings!.Value),
            null, null, null, crossings, state.GetExtraGuesses());
    }

    private static DailyPlayState ReadState(string? value) =>
        JsonSerializer.Deserialize<DailyPlayState>(value!) ?? throw new InvalidDataException("Invalid daily game result.");

    private sealed class StoredPlay
    {
        public Guid Subject { get; init; }
        public DateOnly Date { get; init; }
        public bool Won { get; init; }
        public bool Finished { get; init; }
        public int? Attempts { get; init; }
        public string? State { get; init; }
        public string? Puzzle { get; init; }
    }
}
