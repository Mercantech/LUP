using System.Security.Claims;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.DailyGames;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed class DailyGameProgressTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private static readonly DateOnly Today = new(2026, 11, 23);

    public async Task InitializeAsync()
    {
        SQLitePCL.Batteries_V2.Init();
        await _connection.OpenAsync();
        await using var db = Open();
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync() => await _connection.DisposeAsync();

    [Fact]
    public async Task HistoryUsesExistingResultsWithoutPublishingAnswersAndPagesNewestFirst()
    {
        await using var db = Open();
        var me = Guid.NewGuid();
        var other = Guid.NewGuid();
        for (var offset = 0; offset <= 30; offset++)
        {
            var date = Today.AddDays(-offset);
            db.WordlePuzzles.Add(new() { Date = date, Answer = "facit", Explanation = "hemmelighed" });
            db.WordlePlays.Add(new() { UserSub = me, Date = date, Status = WordleStatus.Won, Attempts = 3 });
        }
        db.WordlePlays.Add(new() { UserSub = other, Date = Today, Status = WordleStatus.Won, Attempts = 1 });
        await db.SaveChangesAsync();

        var controller = Controller(db, me);
        var first = Ok<DailyHistory>(await controller.History(DailyGameProgressCatalog.Wordle, default));
        Assert.Equal(Today, first.AsOf);
        Assert.Equal(DailyGameDayStatus.Completed, first.DayStatus);
        Assert.Equal(new DateTimeOffset(2026, 11, 23, 23, 0, 0, TimeSpan.Zero), first.NextRoundAt);
        Assert.Equal((31, 31, 31, 31), (first.Completed, first.Wins, first.Streak, first.BestStreak));
        Assert.True(first.HasMore);
        Assert.Equal(Today, first.Entries[0].Date);
        Assert.Equal(40, first.Entries[0].Score);
        Assert.DoesNotContain("facit", JsonSerializer.Serialize(first));
        Assert.DoesNotContain("hemmelighed", JsonSerializer.Serialize(first));
        var last = Ok<DailyHistory>(await controller.History(DailyGameProgressCatalog.Wordle, default, 2));
        Assert.Equal((first.AsOf, first.DayStatus, first.NextRoundAt), (last.AsOf, last.DayStatus, last.NextRoundAt));
        Assert.Equal(Today.AddDays(-30), Assert.Single(last.Entries).Date);
        Assert.False(last.HasMore);
        var nextDay = Controller(db, me, first.NextRoundAt);
        var retriedPage = Ok<DailyHistory>(await nextDay.History(DailyGameProgressCatalog.Wordle, default, 2));
        Assert.Equal(Today.AddDays(1), retriedPage.AsOf);
        Assert.Equal(DailyGameDayStatus.NotStarted, retriedPage.DayStatus);
        Assert.Equal(first.NextRoundAt.AddDays(1), retriedPage.NextRoundAt);
        Assert.Equal(last.Entries.ToArray(), retriedPage.Entries);
        db.WordlePuzzles.Add(new() { Date = retriedPage.AsOf });
        db.WordlePlays.Add(new() { UserSub = me, Date = retriedPage.AsOf, Status = WordleStatus.Playing, Attempts = 1 });
        await db.SaveChangesAsync();
        var started = Ok<DailyHistory>(await nextDay.History(DailyGameProgressCatalog.Wordle, default));
        Assert.Equal(DailyGameDayStatus.Playing, started.DayStatus);
        Assert.Equal(first.Completed, started.Completed);
        Assert.Equal(first.Entries.ToArray(), started.Entries);
        Assert.Empty(Ok<DailyHistory>(await controller.History(DailyGameIds.Word, default)).Entries);
        Assert.IsType<BadRequestObjectResult>(await controller.History(DailyGameIds.Word, default, 0));
    }

    [Fact]
    public async Task OverviewUsesOnlyTheAccountsOfficialRoundsAndKeepsEarnedBadgesAfterABreak()
    {
        await using var db = Open();
        var me = Guid.NewGuid();
        var other = Guid.NewGuid();
        var today = new DateOnly(2030, 10, 27);
        var tomorrow = today.AddDays(1);
        var controller = Controller(db, me, new DateTimeOffset(2030, 10, 26, 22, 5, 0, TimeSpan.Zero));
        for (var offset = 2; offset <= 101; offset++)
        {
            var date = today.AddDays(-offset);
            db.WordlePuzzles.Add(new() { Date = date });
            db.WordlePlays.Add(new() { Date = date, UserSub = me, Status = WordleStatus.Lost });
        }
        db.WordlePuzzles.AddRange(new WordlePuzzle { Date = today }, new WordlePuzzle { Date = tomorrow });
        db.WordlePlays.AddRange(new WordlePlay { Date = today, UserSub = other, Status = WordleStatus.Won },
            new WordlePlay { Date = tomorrow, UserSub = me, Status = WordleStatus.Won });
        db.DailyGamePuzzles.AddRange(new DailyGamePuzzle { Date = today, Game = DailyGameIds.Word },
            new DailyGamePuzzle { Date = today.AddDays(-1), Game = DailyGameIds.Word },
            new DailyGamePuzzle { Date = today, Game = DailyGameIds.Numbers });
        db.DailyGamePlays.AddRange(new DailyGamePlay { Date = today, Game = DailyGameIds.Word, UserSub = me, Status = DailyGameStatus.Playing },
            new DailyGamePlay { Date = today.AddDays(-1), Game = DailyGameIds.Word, UserSub = me, Status = DailyGameStatus.Won },
            new DailyGamePlay { Date = today, Game = DailyGameIds.Numbers, UserSub = me, Status = DailyGameStatus.Lost });
        await db.SaveChangesAsync();

        var overview = Ok<DailyGamesOverview>(await controller.Overview(default));
        Assert.Equal(today, overview.Date);
        Assert.Equal(new DateTimeOffset(2030, 10, 27, 23, 0, 0, TimeSpan.Zero), overview.NextRoundAt);
        Assert.Collection(overview.Games,
            row => Assert.Equal(new(DailyGameProgressCatalog.Wordle, DailyGameDayStatus.NotStarted, 0, 100, 100), row),
            row => Assert.Equal(new(DailyGameIds.Word, DailyGameDayStatus.Playing, 1, 1, 1), row),
            row => Assert.Equal(new(DailyGameIds.Numbers, DailyGameDayStatus.Completed, 1, 1, 1), row),
            row => Assert.Equal(new(DailyGameIds.Route, DailyGameDayStatus.NotStarted, 0, 0, 0), row));
        foreach (var game in overview.Games)
        {
            var history = Ok<DailyHistory>(await controller.History(game.Game, default, 2));
            Assert.Equal((overview.Date, overview.NextRoundAt, game.Status, game.Completed, game.Streak),
                (history.AsOf, history.NextRoundAt, history.DayStatus, history.Completed, history.Streak));
        }
        var wordle = overview.Games[0];
        Assert.Equal(250, DailyGameProgressCatalog.NextBadge(wordle.BestStreak));
        var repeated = Ok<DailyGamesOverview>(await controller.Overview(default));
        Assert.Equal(overview.Games.ToArray(), repeated.Games);
        controller.HttpContext.User = new ClaimsPrincipal();
        Assert.IsType<UnauthorizedResult>(await controller.Overview(default));
    }

    [Fact]
    public void EachGameHasTheSameFiveDistinctPermanentMilestones()
    {
        int[] expected = [100, 250, 365, 500, 1000];
        Assert.Equal(expected, DailyGameProgressCatalog.BadgeMilestones);
        Assert.Equal(["Lille", "Mellem", "Stor", "Mega", "Ultra mega"], expected.Select(DailyGameProgressCatalog.BadgeTierName));
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], DailyGameProgressCatalog.NextBadge(expected[i] - 1));
            Assert.Equal(i + 1 < expected.Length ? expected[i + 1] : (int?)null,
                DailyGameProgressCatalog.NextBadge(expected[i]));
        }
        var ids = DailyGameProgressCatalog.Games.SelectMany(game =>
            expected.Select(days => DailyGameProgressCatalog.BadgeId(game.Id, days)));
        Assert.Equal(expected.Length * DailyGameProgressCatalog.Games.Count, ids.Distinct().Count());
        foreach (var game in DailyGameProgressCatalog.Games)
            foreach (var days in expected)
                Assert.Equal($"/images/badges/daily/{game.Id}-{days}.webp", DailyGameProgressCatalog.BadgeArtPath(game.Id, days));
    }

    [Fact]
    public async Task RankingsRequireOptInRespectHoldAccessAndGiveEqualScoresEqualRank()
    {
        await using var db = Open();
        var me = Guid.NewGuid();
        var peer = Guid.NewGuid();
        var outsider = Guid.NewGuid();
        var hidden = Guid.NewGuid();
        var hold = new Hold { Id = Guid.NewGuid(), Name = "H1", Forloeb = new Forloeb { Id = Guid.NewGuid(), Name = "H1" } };
        db.Hold.Add(hold);
        db.Memberships.AddRange(new Membership { Hold = hold, UserSub = me }, new Membership { Hold = hold, UserSub = peer },
            new Membership { Hold = hold, UserSub = hidden });
        db.ProfileNames.AddRange(new ProfileName { UserSub = me, DisplayName = "Vera" },
            new ProfileName { UserSub = peer, DisplayName = "Ægir" },
            new ProfileName { UserSub = outsider, DisplayName = "Ude" },
            new ProfileName { UserSub = hidden, DisplayName = "Skjult" });
        db.WordlePuzzles.Add(new() { Date = Today });
        db.WordlePlays.AddRange(new WordlePlay { Date = Today, UserSub = me, Attempts = 2, Status = WordleStatus.Won },
            new WordlePlay { Date = Today, UserSub = peer, Attempts = 2, Status = WordleStatus.Won },
            new WordlePlay { Date = Today, UserSub = outsider, Attempts = 1, Status = WordleStatus.Won },
            new WordlePlay { Date = Today, UserSub = hidden, Attempts = 1, Status = WordleStatus.Won });
        await db.SaveChangesAsync();

        var controller = Controller(db, me);
        var settings = Ok<DailyRankingSettings>(await controller.Settings(default));
        Assert.False(settings.Visible);
        Assert.Equal(hold.Id, Assert.Single(settings.Holds).Id);
        Assert.True(Ok<DailyRankingSettings>(await controller.SetVisibility(new(true), default)).Visible);
        await Controller(db, peer).SetVisibility(new(true), default);
        await Controller(db, outsider).SetVisibility(new(true), default);
        var group = Ok<DailyLeaderboard>(await controller.Leaderboard(DailyGameProgressCatalog.Wordle, default, "week", hold.Id));
        Assert.Equal(Today, group.From);
        Assert.Equal(Today.AddDays(6), group.To);
        Assert.Equal(["Vera", "Ægir"], group.Entries.Select(entry => entry.Name));
        Assert.All(group.Entries, entry => Assert.Equal(1, entry.Rank));
        Assert.True(group.Own?.IsMe);
        Assert.IsType<NotFoundResult>(await Controller(db, outsider)
            .Leaderboard(DailyGameProgressCatalog.Wordle, default, "day", hold.Id));

        var global = Ok<DailyLeaderboard>(await controller.Leaderboard(DailyGameProgressCatalog.Wordle, default));
        Assert.Equal(["Ude", "Vera", "Ægir"], global.Entries.Select(entry => entry.Name));
        Assert.Equal(2, global.Own?.Rank);
        Assert.False(Ok<DailyRankingSettings>(await controller.SetVisibility(new(false), default)).Visible);
        var hiddenAgain = Ok<DailyLeaderboard>(await controller.Leaderboard(DailyGameProgressCatalog.Wordle, default));
        Assert.Null(hiddenAgain.Own);
        Assert.DoesNotContain(hiddenAgain.Entries, entry => entry.Name is "Vera" or "Skjult");
    }

    [Fact]
    public async Task BothDailyGamesRetainTheirOwnScoresAndOnlyStoredDisplayNamesArePublished()
    {
        await using var db = Open();
        var me = Guid.NewGuid();
        var controller = Controller(db, me);
        Assert.IsType<UnprocessableEntityObjectResult>(await controller.SetVisibility(new(true), default));
        var profile = new ProfileName { UserSub = me, DisplayName = "test@example.invalid" };
        db.ProfileNames.Add(profile);
        await db.SaveChangesAsync();
        Assert.IsType<UnprocessableEntityObjectResult>(await controller.SetVisibility(new(true), default));
        profile.DisplayName = "Eva";
        await db.SaveChangesAsync();
        controller.Request.Headers[ProfileNameRules.SubjectHeader] = Guid.NewGuid().ToString();
        Assert.IsType<ConflictObjectResult>(await controller.SetVisibility(new(true), default));
        controller.Request.Headers[ProfileNameRules.SubjectHeader] = me.ToString();
        await controller.SetVisibility(new(true), default);

        db.DailyGamePuzzles.AddRange(
            new DailyGamePuzzle { Date = Today, Game = DailyGameIds.Word },
            new DailyGamePuzzle { Date = Today, Game = DailyGameIds.Numbers,
                DataJson = JsonSerializer.Serialize(new DailyPuzzleData("bilbo", "Regnestykker", Target: 250)) });
        db.DailyGamePlays.AddRange(
            new DailyGamePlay { Date = Today, Game = DailyGameIds.Word, UserSub = me, Status = DailyGameStatus.Won,
                StateJson = JsonSerializer.Serialize(new DailyPlayState { HintCount = 1, Guesses = ["ord", "facit"] }) },
            new DailyGamePlay { Date = Today, Game = DailyGameIds.Numbers, UserSub = me, Status = DailyGameStatus.Lost,
                StateJson = JsonSerializer.Serialize(new DailyPlayState { Value = 248 }) });
        await db.SaveChangesAsync();
        var history = Ok<DailyHistory>(await controller.History(DailyGameIds.Word, default));
        var word = Assert.Single(history.Entries);
        Assert.Equal((35, 2, 1), (word.Score, word.Attempts, word.Hints));
        var numbers = Assert.Single(Ok<DailyHistory>(await controller.History(DailyGameIds.Numbers, default)).Entries);
        Assert.Equal(98, numbers.Score);
        Assert.Equal(2, numbers.Distance);
        Assert.False(numbers.Won);
        var board = Ok<DailyLeaderboard>(await controller.Leaderboard(DailyGameIds.Numbers, default, "month"));
        Assert.Equal(1, board.From.Day);
        Assert.Equal(30, board.To.Day);
        Assert.Equal("Eva", Assert.Single(board.Entries).Name);
        Assert.Equal(98, board.Own?.Score);
        Assert.DoesNotContain("test@example.invalid", JsonSerializer.Serialize(board));
        Assert.DoesNotContain(me.ToString(), JsonSerializer.Serialize(board));

        await db.ProfileNames.Where(name => name.UserSub == me).ExecuteDeleteAsync();
        Assert.Empty(Ok<DailyLeaderboard>(await controller.Leaderboard(DailyGameIds.Numbers, default)).Entries);
        Assert.Empty(db.DailyGameRankingPreferences);
    }

    [Fact]
    public async Task RouteRanksActualCrossingsTodayAndAddsPointsAcrossTheMonth()
    {
        await using var db = Open();
        var game = DailyGameIds.Route;
        var me = Guid.NewGuid();
        var peer = Guid.NewGuid();
        var tied = Guid.NewGuid();
        db.ProfileNames.AddRange(new ProfileName { UserSub = me, DisplayName = "Vera" },
            new ProfileName { UserSub = peer, DisplayName = "Adam" }, new ProfileName { UserSub = tied, DisplayName = "Sofie" });
        var yesterday = Today.AddDays(-1);
        db.DailyGamePuzzles.AddRange(new DailyGamePuzzle { Game = game, Date = Today },
            new DailyGamePuzzle { Game = game, Date = yesterday });
        db.DailyGamePlays.AddRange(Result(me, Today, 103), Result(peer, Today, 105), Result(tied, Today, 103),
            Result(peer, yesterday, 3));
        await db.SaveChangesAsync();
        foreach (var subject in new[] { me, peer, tied })
            await Controller(db, subject).SetVisibility(new(true), default);
        var controller = Controller(db, me);
        var today = Ok<DailyLeaderboard>(await controller.Leaderboard(game, default));
        Assert.Equal([1, 1, 3], today.Entries.Select(entry => entry.Rank));
        Assert.Equal([103, 103, 105], today.Entries.Select(entry => entry.Crossings!.Value));
        Assert.All(today.Entries, entry => Assert.Equal(1, entry.Score));
        var month = Ok<DailyLeaderboard>(await controller.Leaderboard(game, default, "month"));
        Assert.Equal(("Adam", 101, 2), (month.Entries[0].Name, month.Entries[0].Score, month.Entries[0].Played));
        Assert.All(month.Entries, entry => Assert.Null(entry.Crossings));
        var history = Ok<DailyHistory>(await controller.History(game, default));
        var entry = Assert.Single(history.Entries);
        Assert.Equal((1, 103, 0), (entry.Score, entry.Crossings, entry.ExtraGuesses));
        Assert.Equal((1, 1, 1), (history.Streak, history.Wins, history.Completed));

        DailyGamePlay Result(Guid subject, DateOnly date, int crossings) => new()
        {
            Game = game, UserSub = subject, Date = date, Status = DailyGameStatus.Won,
            StateJson = JsonSerializer.Serialize(new DailyPlayState
            {
                RoutePath = [.. Enumerable.Range(0, crossings - 2).Select(i => i % 2 == 0 ? "DNK" : "DEU"),
                    "DEU", "AUT", "ITA"],
                ShortestCrossings = 3
            })
        };
    }

    [Fact]
    public async Task RouteBreaksTiesByExtraGuessesAcrossHoldsPeriodsAndTheTop50Boundary()
    {
        await using var db = Open();
        var game = DailyGameIds.Route;
        var date = Today.AddDays(1);
        var me = Guid.NewGuid();
        var peer = Guid.NewGuid();
        var hold = new Hold { Id = Guid.NewGuid(), Name = "Rutehold", Forloeb = new Forloeb { Id = Guid.NewGuid(), Name = "H1" } };
        db.Hold.Add(hold);
        db.DailyGamePuzzles.AddRange(new DailyGamePuzzle { Game = game, Date = Today },
            new DailyGamePuzzle { Game = game, Date = date });

        void AddPlayer(Guid subject, string name, bool inHold)
        {
            db.ProfileNames.Add(new ProfileName { UserSub = subject, DisplayName = name });
            db.DailyGameRankingPreferences.Add(new() { UserSub = subject });
            if (inHold) db.Memberships.Add(new Membership { Hold = hold, UserSub = subject });
        }

        void AddResult(Guid subject, DateOnly played, DailyPlayState state)
        {
            state.RoutePath = ["DNK", "DEU", "AUT"];
            state.ShortestCrossings = 2;
            db.DailyGamePlays.Add(new() { Game = game, Date = played, UserSub = subject, Status = DailyGameStatus.Won,
                StateJson = JsonSerializer.Serialize(state) });
        }

        for (var i = 0; i < 50; i++)
        {
            var subject = Guid.NewGuid();
            AddPlayer(subject, $"Spiller {i:D2}", i == 0);
            AddResult(subject, date, new() { RevealedCodes = ["DNK", "AUT", "DEU"] });
        }
        AddPlayer(me, "Vera", true);
        AddPlayer(peer, "Bo", true);
        // The older travel game allowed repeated guesses. Its stored route and score stay official.
        AddResult(me, date, new() { RouteGuesses = [new("DNK", "ISL", false), new("DNK", "ISL", false),
            new("DNK", "DEU", true), new("DEU", "AUT", true)] });
        AddResult(peer, date, new() { RevealedCodes = ["DNK", "AUT", "SGP", "DEU"] });
        AddResult(me, Today, new() { RevealedCodes = ["DNK", "AUT", "NZL", "DEU"] });
        AddResult(peer, Today, new() { RevealedCodes = ["DNK", "AUT", "NZL", "SWE", "DEU"] });
        await db.SaveChangesAsync();

        var controller = Controller(db, me, new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero));
        var global = Ok<DailyLeaderboard>(await controller.Leaderboard(game, default));
        Assert.Equal(50, global.Entries.Count);
        Assert.All(global.Entries, row => Assert.Equal((1, 2, 0), (row.Rank, row.Crossings, row.ExtraGuesses)));
        Assert.DoesNotContain(global.Entries, row => row.IsMe);
        Assert.Equal((51, 2, 1), (global.Own!.Rank, global.Own.Crossings, global.Own.ExtraGuesses));

        var group = Ok<DailyLeaderboard>(await controller.Leaderboard(game, default, "day", hold.Id));
        Assert.Equal([("Spiller 00", 1), ("Bo", 2), ("Vera", 2)], group.Entries.Select(row => (row.Name, row.Rank)));
        Assert.Equal(group.Own, group.Entries.Last());
        foreach (var period in new[] { "week", "month" })
        {
            var board = Ok<DailyLeaderboard>(await controller.Leaderboard(game, default, period, hold.Id));
            Assert.Equal([("Vera", 200, 2, 1), ("Bo", 200, 3, 2), ("Spiller 00", 100, 0, 3)],
                board.Entries.Select(row => (row.Name, row.Score, row.ExtraGuesses!.Value, row.Rank)));
            Assert.All(board.Entries, row => Assert.Null(row.Crossings));
        }
        var history = Ok<DailyHistory>(await controller.History(game, default));
        Assert.Equal([date, Today], history.Entries.Select(row => row.Date));
        Assert.All(history.Entries, row => Assert.Equal((2, 1, 100), (row.Crossings, row.ExtraGuesses, row.Score)));
    }

    private AppDbContext Open() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private static DailyGameProgressController Controller(AppDbContext db, Guid subject, DateTimeOffset? instant = null)
    {
        // 23:30 UTC is already Monday in Copenhagen.
        var clock = new FixedClock(instant ?? new DateTimeOffset(2026, 11, 22, 23, 30, 0, TimeSpan.Zero));
        var controller = new DailyGameProgressController(db, clock)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", subject.ToString())], "test"))
                }
            }
        };
        controller.Request.Headers[ProfileNameRules.SubjectHeader] = subject.ToString();
        return controller;
    }

    private static T Ok<T>(IActionResult result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);

    private sealed class FixedClock(DateTimeOffset instant) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => instant;
    }
}
