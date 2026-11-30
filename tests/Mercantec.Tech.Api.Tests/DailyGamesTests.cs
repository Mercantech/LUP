using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.DailyGames;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Wordle;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Mercantec.Tech.Api.Tests;

public sealed class DailyGamesTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly Guid _user = Guid.NewGuid();
    private readonly TestClock _clock = new(new DateTimeOffset(2026, 11, 14, 10, 0, 0, TimeSpan.Zero));
    private static readonly DateOnly Day = DailyGameRules.Start;
    private const string Word = DailyGameIds.Word;
    private const string Numbers = DailyGameIds.Numbers;
    private const string Route = DailyGameIds.Route;

    public async Task InitializeAsync()
    {
        SQLitePCL.Batteries_V2.Init();
        await _connection.OpenAsync();
        await using var db = Open();
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync() => await _connection.DisposeAsync();

    [Fact]
    public void RouteRotatesFiveRegionsAndChoosesReachablePairsDeterministically()
    {
        var regions = new List<string>();
        var key = new byte[32];
        for (var day = 0; day < 50; day++)
        {
            var puzzle = DailyGameRules.Create(Route, Day.AddDays(day), key);
            var route = puzzle.Route!;
            regions.Add(route.RegionId);
            var repeated = DailyGameRules.Create(Route, Day.AddDays(day), key).Route!;
            Assert.Equal((route.StartCode, route.GoalCode), (repeated.StartCode, repeated.GoalCode));
            Assert.InRange(puzzle.ShortestCrossings!.Value, 2, 6);
            var countries = route.Countries.ToDictionary(country => country.Code);
            var frontier = new HashSet<string> { route.StartCode };
            for (var step = 0; step < puzzle.ShortestCrossings; step++)
            {
                Assert.DoesNotContain(route.GoalCode, frontier);
                frontier = frontier.SelectMany(code => countries[code].Borders).ToHashSet();
            }
            Assert.Contains(route.GoalCode, frontier);
        }
        Assert.Equal(5, regions.Take(5).Distinct().Count());
        Assert.Equal(regions.Take(45), regions.Skip(5));
    }

    [Fact]
    public async Task RouteRestoresConfirmedDetoursAndLocksTheFirstArrival()
    {
        await using var db = Open();
        var route = new DailyRouteDay("europa", "Europa", "DNK", "AUT",
            [new("DNK", "Danmark", ["DEU"]), new("DEU", "Tyskland", ["DNK", "AUT"]), new("AUT", "Østrig", ["DEU"])]);
        db.DailyGamePuzzles.Add(new() { Game = Route, Date = Day,
            DataJson = JsonSerializer.Serialize(new DailyPuzzleData(DailyGameHosts.Route, "Europa", Route: route, ShortestCrossings: 2)) });
        await db.SaveChangesAsync();
        var player = Controller(db, _user);
        var start = Ok(await player.Round(Route, default));
        Assert.Equal(["DNK"], start.RoutePath);
        Assert.Null(start.ShortestCrossings);
        Assert.Equal("AUT", start.Day.Route?.GoalCode);
        var jump = Assert.IsType<UnprocessableEntityObjectResult>(await player.Travel(Route, Travel(0, "AUT"), default));
        Assert.Equal("invalid_border", Assert.IsType<DailyGameRound>(jump.Value).Error);

        var step = Travel(0, "DEU");
        var first = Ok(await player.Travel(Route, step, default));
        var retried = Ok(await player.Travel(Route, step, default));
        Assert.Equal(first.Version, retried.Version);
        Assert.Equal(["DNK", "DEU"], first.RoutePath);
        Assert.Equal(0, first.Streak);
        Assert.IsType<ConflictObjectResult>(await player.Travel(Route, Travel(0, "DNK"), default));
        await player.Travel(Route, Travel(1, "DNK"), default);
        await using var reloadedDb = Open();
        var reloaded = Controller(reloadedDb, _user);
        Assert.Equal(["DNK", "DEU", "DNK"], Ok(await reloaded.Round(Route, default)).RoutePath);
        Assert.Equal(["DNK"], Ok(await Controller(reloadedDb, Guid.NewGuid()).Round(Route, default)).RoutePath);
        await reloaded.Travel(Route, Travel(2, "DEU"), default);
        var won = Ok(await reloaded.Travel(Route, Travel(3, "AUT"), default));
        Assert.Equal(DailyGameStatus.Won, won.Status);
        Assert.Equal((2, 98, 1, 4), (won.ShortestCrossings, won.Score, won.Streak, won.Version));
        var locked = Ok(await reloaded.Travel(Route, Travel(4, "DEU"), default));
        Assert.Equal(won.RoutePath, locked.RoutePath);
        Assert.Equal(won.Version, locked.Version);

        await Controller(reloadedDb, Guid.NewGuid()).Travel(Route, Travel(0, "DEU"), default);
        using var export = JsonDocument.Parse(Assert.IsType<FileContentResult>(
            await new PrivacyController(reloadedDb) { ControllerContext = reloaded.ControllerContext }.Export(default)).FileContents);
        var ownRoute = Assert.Single(export.RootElement.GetProperty("PlatformRecords").GetProperty("dailyGamePlays").EnumerateArray());
        Assert.Equal(won.RoutePath, ownRoute.GetProperty("routePath").EnumerateArray().Select(code => code.GetString()));
        Assert.Equal(4, ownRoute.GetProperty("crossings").GetInt32());

        _clock.Now = new DateTimeOffset(2026, 11, 14, 23, 0, 0, TimeSpan.Zero);
        var stale = Assert.IsType<ConflictObjectResult>(await reloaded.Travel(Route, Travel(4, "DEU"), default));
        var nextDay = Assert.IsType<DailyGameRound>(stale.Value);
        Assert.Equal("day_changed", nextDay.Error);
        Assert.Equal(1, nextDay.Streak);
        Assert.Single(nextDay.RoutePath!);
        Assert.Null(nextDay.ShortestCrossings);
    }

    private static DailyGameMove Travel(int version, string code) => new(Day, version, Guid.NewGuid(), CountryCode: code);

    [Fact]
    public async Task WorldGuessCatalogHidesBordersAndWrongGuessesSurviveReloadWithoutMoving()
    {
        await using var db = Open();
        var player = Controller(db, _user);
        player.Request.QueryString = new QueryString("?mode=guess");
        var publicDay = Assert.IsType<DailyGameDay>(Assert.IsType<OkObjectResult>(await player.Daily(Route, default)).Value);
        var route = publicDay.Route!;
        var catalog = route.Catalog!.ToDictionary(country => country.Code, country => country.Name);
        Assert.Equal(250, catalog.Count);
        Assert.Equal("Island", catalog["ISL"]);
        Assert.Equal("Japan", catalog["JPN"]);
        Assert.Equal("Antarktis", catalog["ATA"]);
        Assert.Equal("Grønland", catalog["GRL"]);
        Assert.Equal("Tuvalu", catalog["TUV"]);
        Assert.All(route.Countries, country => Assert.Empty(country.Borders));
        var start = Ok(await player.Round(Route, default));
        Assert.Empty(start.RouteGuesses!);

        var unknown = Assert.IsType<UnprocessableEntityObjectResult>(await player.Travel(Route, Travel(0, "ZZZ"), default));
        var rejected = Assert.IsType<DailyGameRound>(unknown.Value);
        Assert.Equal("unknown_country", rejected.Error);
        Assert.Equal(0, rejected.Version);
        var guess = Travel(0, "ISL");
        var wrong = Ok(await player.Travel(Route, guess, default));
        Assert.Equal(1, wrong.Version);
        Assert.Equal(new(route.StartCode, "ISL", false), Assert.Single(wrong.RouteGuesses!));
        Assert.Equal([route.StartCode], wrong.RoutePath);
        Assert.Equal((0, null), (wrong.Streak, wrong.Score));
        Assert.Equal(DailyGameStatus.Playing, wrong.Status);
        Assert.Null(wrong.Error);
        Assert.All(wrong.Day.Route!.Countries, country => Assert.Empty(country.Borders));
        Assert.Equal(wrong.Version, Ok(await player.Travel(Route, guess, default)).Version);
        Assert.IsType<ConflictObjectResult>(await player.Travel(Route, Travel(0, "JPN"), default));

        await using var reopened = Open();
        var samePlayer = Controller(reopened, _user);
        samePlayer.Request.QueryString = new QueryString("?mode=guess");
        var restored = Ok(await samePlayer.Round(Route, default));
        Assert.Equal(wrong.RouteGuesses, restored.RouteGuesses);
        Assert.Equal(wrong.RoutePath, restored.RoutePath);
        using var export = JsonDocument.Parse(Assert.IsType<FileContentResult>(
            await new PrivacyController(reopened) { ControllerContext = samePlayer.ControllerContext }.Export(default)).FileContents);
        var own = Assert.Single(export.RootElement.GetProperty("PlatformRecords").GetProperty("dailyGamePlays").EnumerateArray());
        Assert.Equal("ISL", Assert.Single(own.GetProperty("routeGuesses").EnumerateArray()).GetProperty("CountryCode").GetString());
        Assert.Equal(0, own.GetProperty("crossings").GetInt32());
    }

    [Fact]
    public async Task LegacySavedPathBecomesGuessHistoryAndOnlyFinishedRoundGetsPracticeBorders()
    {
        await using var db = Open();
        var route = new DailyRouteDay("europa", "Europa", "DNK", "AUT",
            [new("DNK", "Danmark", ["DEU"]), new("DEU", "Tyskland", ["DNK", "AUT"]), new("AUT", "Østrig", ["DEU"])]);
        db.DailyGamePuzzles.Add(new() { Game = Route, Date = Day,
            DataJson = JsonSerializer.Serialize(new DailyPuzzleData(DailyGameHosts.Route, "Europa", Route: route, ShortestCrossings: 2)) });
        db.DailyGamePlays.Add(new() { Game = Route, Date = Day, UserSub = _user, Version = 1, Status = DailyGameStatus.Playing,
            StateJson = """{"RoutePath":["DNK","DEU"]}""" });
        await db.SaveChangesAsync();
        var player = Controller(db, _user);
        var legacy = Ok(await player.Round(Route, default));
        Assert.Null(legacy.RouteGuesses);
        Assert.Contains("DEU", legacy.Day.Route!.Countries[0].Borders);
        player.Request.QueryString = new QueryString("?mode=guess");
        var restored = Ok(await player.Round(Route, default));
        Assert.Equal(new("DNK", "DEU", true), Assert.Single(restored.RouteGuesses!));
        var incorrect = Ok(await player.Travel(Route, Travel(1, "TUV"), default));
        Assert.Equal(2, incorrect.Version);
        Assert.Equal(["DNK", "DEU"], incorrect.RoutePath);
        var finished = Ok(await player.Travel(Route, Travel(2, "AUT"), default));
        Assert.Equal(DailyGameStatus.Won, finished.Status);
        Assert.Equal(100, finished.Score);
        Assert.Equal(1, finished.Streak);
        Assert.Equal(["DNK", "DEU", "AUT"], finished.RoutePath);
        Assert.Equal(new DailyRouteGuess[] { new("DNK", "DEU", true), new("DEU", "TUV", false), new("DEU", "AUT", true) },
            finished.RouteGuesses);
        Assert.Contains("DEU", finished.Day.Route!.Countries[0].Borders);
        Assert.Equal(finished.Version, Ok(await player.Travel(Route, Travel(3, "ISL"), default)).Version);
        var publicDay = Assert.IsType<DailyGameDay>(Assert.IsType<OkObjectResult>(await player.Daily(Route, default)).Value);
        Assert.All(publicDay.Route!.Countries, country => Assert.Empty(country.Borders));
    }

    private static DailyRouteDay ConnectionMap() => new("europa", "Europa", "DNK", "ITA",
        [new("DNK", "Danmark", ["DEU"]), new("DEU", "Tyskland", ["DNK", "FRA", "AUT"]),
            new("FRA", "Frankrig", ["DEU", "ITA"]), new("AUT", "Østrig", ["DEU", "ITA"]), new("ITA", "Italien", ["AUT", "FRA"])]);

    private static void AddConnectionPuzzle(AppDbContext db) => db.DailyGamePuzzles.Add(new()
    {
        Game = Route, Date = Day, DataJson = JsonSerializer.Serialize(
            new DailyPuzzleData(DailyGameHosts.Route, "Europa", Route: ConnectionMap(), ShortestCrossings: 3))
    });

    [Fact]
    public async Task ConnectFindsShortestPathAcrossRevealedCountriesAndLocksDistinctExtraGuesses()
    {
        await using var db = Open();
        AddConnectionPuzzle(db);
        await db.SaveChangesAsync();
        var player = Controller(db, _user);
        player.Request.QueryString = new("?mode=connect");
        var empty = Ok(await player.Round(Route, default));
        Assert.Equal(["DNK", "ITA"], empty.RevealedCodes);
        Assert.Empty(empty.RoutePath!);
        Assert.Null(empty.ExtraGuesses);
        Assert.Equal(0, Ok(await player.Travel(Route, Travel(0, "ITA"), default)).Version);
        Assert.Empty(db.DailyGamePlays);
        var firstMove = Travel(0, "FRA");
        var first = Ok(await player.Travel(Route, firstMove, default));
        Assert.Equal(["DNK", "ITA", "FRA"], first.RevealedCodes);
        Assert.Equal(["ITA"], first.Day.Route!.Countries.Single(country => country.Code == "FRA").Borders);
        Assert.Empty(first.Day.Route!.Countries.Single(country => country.Code == "DEU").Borders);
        Assert.Equal(first.Version, Ok(await player.Travel(Route, firstMove, default)).Version);
        Assert.Equal(first.Version, Ok(await player.Travel(Route, Travel(1, "FRA"), default)).Version);
        var worldGuess = Ok(await player.Travel(Route, Travel(1, "JPN"), default));
        Assert.Null(worldGuess.Error);
        Assert.Null(worldGuess.ExtraGuesses);
        Assert.Empty(worldGuess.RoutePath!);
        Assert.IsType<UnprocessableEntityObjectResult>(await player.Travel(Route, Travel(2, "ZZZ"), default));
        Assert.IsType<ConflictObjectResult>(await player.Travel(Route, Travel(1, "AUT"), default));
        await using var reopened = Open();
        var samePlayer = Controller(reopened, _user);
        samePlayer.Request.QueryString = new("?mode=guess");
        Assert.IsType<ConflictObjectResult>(await samePlayer.Travel(Route, Travel(2, "DEU"), default));
        samePlayer.Request.QueryString = new("?mode=connect");
        Assert.Equal(worldGuess.RevealedCodes, Ok(await samePlayer.Round(Route, default)).RevealedCodes);
        await samePlayer.Travel(Route, Travel(2, "AUT"), default);
        var won = Ok(await samePlayer.Travel(Route, Travel(3, "DEU"), default));
        Assert.Equal(DailyGameStatus.Won, won.Status);
        Assert.Equal(["DNK", "DEU", "AUT", "ITA"], won.RoutePath);
        Assert.Equal(["DNK", "ITA", "FRA", "JPN", "AUT", "DEU"], won.RevealedCodes);
        Assert.Equal((2, 100, 1, 4), (won.ExtraGuesses, won.Score, won.Streak, won.Version));
        Assert.Equal(won.RoutePath, DailyRouteConnections.FindPath(won.Day.Route!, won.RevealedCodes!));
        Assert.Equal(2, DailyRouteConnections.CountExtra(won.RevealedCodes!, won.RoutePath!));
        Assert.Equal(won.RevealedCodes, Ok(await samePlayer.Travel(Route, Travel(4, "ISL"), default)).RevealedCodes);
        var publicDay = Assert.IsType<DailyGameDay>(Assert.IsType<OkObjectResult>(await samePlayer.Daily(Route, default)).Value);
        Assert.All(publicDay.Route!.Countries, country => Assert.Empty(country.Borders));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConnectMigratesActiveRoundsAndKeepsAnExistingOfficialWin(bool alreadyWon)
    {
        await using var db = Open();
        AddConnectionPuzzle(db);
        var state = new DailyPlayState
        {
            RoutePath = alreadyWon ? ["DNK", "DEU", "DNK", "DEU", "AUT", "ITA"] : ["DNK", "DEU"],
            RouteGuesses = [new("DNK", "AUT", false), new("DNK", "JPN", false), new("DNK", "JPN", false),
                new("DNK", "DEU", true)],
            ShortestCrossings = alreadyWon ? 3 : null
        };
        db.DailyGamePlays.Add(new() { Game = Route, Date = Day, UserSub = _user, Version = 7,
            Status = alreadyWon ? DailyGameStatus.Won : DailyGameStatus.Playing, StateJson = JsonSerializer.Serialize(state) });
        await db.SaveChangesAsync();
        var player = Controller(db, _user);
        player.Request.QueryString = new("?mode=connect");
        var round = Ok(await player.Round(Route, default));
        Assert.Equal(DailyGameStatus.Won, round.Status);
        Assert.Equal(alreadyWon ? 7 : 8, round.Version);
        Assert.Equal(alreadyWon ? state.RoutePath : ["DNK", "DEU", "AUT", "ITA"], round.RoutePath);
        Assert.Equal(alreadyWon ? 98 : 100, round.Score);
        Assert.Equal(1, round.ExtraGuesses);
        Assert.Equal(round.Version, Ok(await player.Round(Route, default)).Version);
        Assert.Equal(DailyGameStatus.Won, (await db.DailyGamePlays.AsNoTracking().SingleAsync()).Status);
    }

    [Fact]
    public void WordPuzzlesRotatePublishedHostsAndHaveUniqueTermsAndExamples()
    {
        var answers = Enumerable.Range(0, 55)
            .Select(offset => DailyGameRules.Create(Word, Day.AddDays(offset), new byte[32])).ToArray();
        var wordle = WordleLexicon.Load();
        Assert.Equal(55, answers.Select(data => data.Answer).Distinct().Count());
        for (var index = 0; index < answers.Length; index++)
        {
            var puzzle = answers[index];
            Assert.Equal(DailyGameHosts.Word[index % DailyGameHosts.Word.Count], puzzle.Host);
            Assert.Equal(2, puzzle.ExtraHints!.Length);
            Assert.DoesNotContain(puzzle.Answer!, puzzle.Clue!, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(puzzle.Answer, DailyGameRules.NormalizeWord(puzzle.Answer));
            Assert.False(wordle.Allows(puzzle.Answer!));
            Assert.False(string.IsNullOrWhiteSpace(puzzle.Explanation));
            Assert.False(string.IsNullOrWhiteSpace(puzzle.Example));
        }
    }

    [Fact]
    public void NumberGeneratorAlwaysGivesAValidSolutionUsingAvailableTiles()
    {
        for (var offset = 0; offset < 1000; offset++)
        {
            var puzzle = DailyGameRules.Create(Numbers, Day.AddDays(offset), new byte[32]);
            Assert.Equal(DailyGameHosts.Numbers[offset % DailyGameHosts.Numbers.Count], puzzle.Host);
            Assert.Equal(6, puzzle.Tiles!.Length);
            Assert.All(puzzle.Tiles!, tile => Assert.InRange(tile, 1, 100));
            Assert.InRange(puzzle.Target!.Value, 100, 999);
            Assert.True(DailyNumberExpression.TryEvaluate(puzzle.Tiles!, ExampleTokens(puzzle), out var actual, out _));
            Assert.Equal(puzzle.Target, actual);
        }
    }

    [Fact]
    public async Task WordHintsAndGuessesArePrivateAndRetrySafe()
    {
        await using var db = Open();
        var player = Controller(db, _user);
        var metadata = Assert.IsType<DailyGameDay>(Assert.IsType<OkObjectResult>(await player.Daily(Word, default)).Value);
        var original = await Puzzle(db, Word);
        Assert.Equal("lupp", metadata.HostSlug);
        Assert.NotNull(metadata.Clue);
        Assert.DoesNotContain("Answer", JsonSerializer.Serialize(metadata));
        Assert.Equal(new string('_', original.Answer!.Length), metadata.WordPattern);
        var started = Ok(await player.Round(Word, default));
        Assert.Null(started.Answer);
        Assert.Equal(metadata.WordPattern, started.Day.WordPattern);
        var invalid = Assert.IsType<UnprocessableEntityObjectResult>(await player.Guess(Word, Move(0, "😀"), default));
        Assert.Equal("invalid_word", Assert.IsType<DailyGameRound>(invalid.Value).Error);

        var hint = Move(0);
        var hinted = Ok(await player.Hint(Word, hint, default));
        Assert.Equal(1, hinted.Version);
        Assert.Single(hinted.Hints);
        Assert.Empty(hinted.Guesses);
        Assert.Null(hinted.Answer);
        Assert.Equal(original.Answer[0], hinted.Day.WordPattern![0]);
        var replay = Ok(await player.Hint(Word, hint, default));
        Assert.Equal(1, replay.Version);
        Assert.Equal(hinted.Day.WordPattern, replay.Day.WordPattern);
        var stale = Assert.IsType<ConflictObjectResult>(await player.Guess(Word, Move(0, "banan"), default));
        Assert.Equal("round_changed", Assert.IsType<DailyGameRound>(stale.Value).Error);
        var twiceHinted = Ok(await player.Hint(Word, Move(1), default));
        Assert.Equal(2, twiceHinted.Hints.Count);
        Assert.Contains('_', twiceHinted.Day.WordPattern!);
        Assert.NotEqual(hinted.Day.WordPattern, twiceHinted.Day.WordPattern);
        Assert.Equal(twiceHinted.Day.WordPattern, Ok(await player.Round(Word, default)).Day.WordPattern);
        var noMore = Assert.IsType<UnprocessableEntityObjectResult>(await player.Hint(Word, Move(2), default));
        Assert.Equal("hints_exhausted", Assert.IsType<DailyGameRound>(noMore.Value).Error);
        var other = Controller(db, Guid.NewGuid());
        var otherRound = Ok(await other.Round(Word, default));
        Assert.Empty(otherRound.Hints);
        Assert.Equal(metadata.WordPattern, otherRound.Day.WordPattern);
        other.Request.Headers["X-LUP-Daily-Subject"] = _user.ToString();
        var account = Assert.IsType<ConflictObjectResult>(await other.Guess(Word, Move(0, "banan"), default));
        Assert.Equal("account_changed", JsonSerializer.SerializeToElement(account.Value).GetProperty("error").GetString());

        var firstGuess = Ok(await player.Guess(Word, Move(2, "banan"), default));
        var duplicate = Assert.IsType<UnprocessableEntityObjectResult>(await player.Guess(Word, Move(3, " BANAN "), default));
        var unchanged = Assert.IsType<DailyGameRound>(duplicate.Value);
        Assert.Equal("already_guessed", unchanged.Error);
        Assert.Equal(firstGuess.Version, unchanged.Version);
        Assert.Equal(["banan"], unchanged.Guesses);

        var correct = original.AcceptedAnswers!.FirstOrDefault() ?? original.Answer!;
        var finished = Ok(await player.Guess(Word, Move(3, " " + correct.ToUpperInvariant() + " "), default));
        Assert.Equal(DailyGameStatus.Won, finished.Status);
        Assert.Equal(original.Answer, finished.Answer);
        Assert.Equal(original.Example, finished.Example);
        Assert.Equal(1, finished.Streak);
        Assert.Equal(0, Ok(await player.Round(Numbers, default)).Streak);
    }

    [Theory]
    [InlineData("bøs-bås", 0, "___-___")]
    [InlineData("rød tråd", 1, "r__ _r__")]
    [InlineData("bøs-bås", 2, "bø_-b__")]
    [InlineData("sø", 2, "s_")]
    [InlineData("aa", 2, "__")]
    public void WordPatternKeepsSeparatorsAndNeverRevealsEntireAnswer(string answer, int hints, string expected)
    {
        Assert.Equal(expected, DailyGameRules.WordPattern(answer, hints));
    }

    [Fact]
    public async Task NumberSubmissionScoresOnServerAndMidnightUsesCopenhagenDate()
    {
        await using var db = Open();
        var player = Controller(db, _user);
        var starting = Ok(await player.Round(Numbers, default));
        Assert.Null(starting.Example);
        Assert.Null(starting.Day.WordPattern);
        var duplicate = Assert.IsType<UnprocessableEntityObjectResult>(
            await player.Submit(Numbers, Move(0, tokens: ["0", "+", "0"]), default));
        Assert.Equal("invalid_expression", Assert.IsType<DailyGameRound>(duplicate.Value).Error);
        var expression = Move(0, tokens: ["0", "+", "1"]);
        var result = Ok(await player.Submit(Numbers, expression, default));
        Assert.Equal(starting.Day.Tiles![0] + starting.Day.Tiles![1], result.Value);
        Assert.Equal(Math.Abs(result.Value!.Value - starting.Day.Target!.Value), result.Distance);
        Assert.Equal(Math.Max(0, 100 - result.Distance!.Value), result.Score);
        Assert.NotNull(result.Example);
        Assert.Equal(1, result.Streak);
        Assert.Equal(result.Expression, Ok(await player.Submit(Numbers, expression, default)).Expression);

        _clock.Now = new DateTimeOffset(2026, 11, 14, 23, 0, 0, TimeSpan.Zero);
        var stale = Assert.IsType<DailyGameRound>(Assert.IsType<ConflictObjectResult>(
            await player.Submit(Numbers, Move(1, tokens: ["0", "+", "1"]), default)).Value);
        Assert.Equal("day_changed", stale.Error);
        Assert.Equal(Day.AddDays(1), stale.Day.Date);
        Assert.Equal("chameleon", stale.Day.HostSlug);
        Assert.Equal(1, stale.Streak);
        var solution = ExampleTokens(await Puzzle(db, Numbers, stale.Day.Date));
        var second = Ok(await player.Submit(Numbers, new(stale.Day.Date, 0, Guid.NewGuid(), Tokens: solution), default));
        Assert.Equal(DailyGameStatus.Won, second.Status);
        Assert.Equal(100, second.Score);
        Assert.Equal(2, second.Streak);
        _clock.Now = _clock.Now.AddDays(2);
        var missed = Ok(await player.Round(Numbers, default));
        Assert.Equal(0, missed.Streak);
        Assert.Equal(2, missed.BestStreak);
    }

    [Fact]
    public async Task PrivacyExportIncludesOnlyOwnDailyRounds()
    {
        await using var db = Open();
        var player = Controller(db, _user);
        await player.Guess(Word, Move(0, "banan"), default);
        await Controller(db, Guid.NewGuid()).Guess(Word, Move(0, "kanin"), default);
        using var package = JsonDocument.Parse(Assert.IsType<FileContentResult>(
            await new PrivacyController(db) { ControllerContext = player.ControllerContext }.Export(default)).FileContents);
        var record = Assert.Single(package.RootElement.GetProperty("PlatformRecords")
            .GetProperty("dailyGamePlays").EnumerateArray());
        Assert.Equal("banan", Assert.Single(record.GetProperty("guesses").EnumerateArray()).GetString());
        Assert.DoesNotContain(db.DailyGameSchedules.Single().Key, package.RootElement.GetRawText());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoTabsCannotSpendTwoMovesAtTheSameVersion(bool prefill)
    {
        var postgresConnection = Environment.GetEnvironmentVariable("LUP_DAILY_GAMES_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(postgresConnection))
        {
            await using var sqlite = new SqliteConnection($"Data Source=daily-game-race-{Guid.NewGuid():N};Mode=Memory;Cache=Shared");
            await sqlite.OpenAsync();
            await CheckRace(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(sqlite.ConnectionString), prefill);
            return;
        }

        var postgres = new NpgsqlConnectionStringBuilder(postgresConnection);
        if (postgres.Host is not ("127.0.0.1" or "localhost") || postgres.Database?.EndsWith("_qa", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("Daily games PostgreSQL tests require a local _qa database.");
        await CheckRace(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgresConnection), prefill);
    }

    private async Task CheckRace(DbContextOptionsBuilder<AppDbContext> options, bool prefill)
    {
        await using var setup = new AppDbContext(options.Options);
        if (setup.Database.IsSqlite()) await setup.Database.EnsureCreatedAsync();
        var player = Controller(setup, _user);
        await player.Daily(Word, default);
        if (prefill) await player.Guess(Word, Move(0, "kanin"), default);

        var version = prefill ? 1 : 0;
        var race = new SaveRace();
        var racingOptions = options.AddInterceptors(race).Options;
        await using var first = new AppDbContext(racingOptions);
        await using var second = new AppDbContext(racingOptions);
        try
        {
            var results = await Task.WhenAll(
                Controller(first, _user).Guess(Word, Move(version, "banan"), default),
                Controller(second, _user).Hint(Word, Move(version), default));
            var winner = Ok(Assert.Single(results.OfType<OkObjectResult>()));
            var loser = Assert.IsType<DailyGameRound>(Assert.Single(results.OfType<ConflictObjectResult>()).Value);
            Assert.Equal("round_changed", loser.Error);
            Assert.Equal(version + 1, winner.Version);
            Assert.Equal(winner.Version, loser.Version);
            Assert.Equal(winner.Guesses, loser.Guesses);
            Assert.Equal(winner.Hints, loser.Hints);
        }
        finally
        {
            await setup.DailyGamePlays.Where(play => play.UserSub == _user).ExecuteDeleteAsync();
        }
    }

    private static string[] ExampleTokens(DailyPuzzleData puzzle)
    {
        var remaining = Enumerable.Range(0, puzzle.Tiles!.Length).ToList();
        return puzzle.Example!.Split(' ').Select(token =>
        {
            if (!int.TryParse(token, out var tile)) return token;
            var index = remaining.First(candidate => puzzle.Tiles[candidate] == tile);
            remaining.Remove(index);
            return index.ToString(CultureInfo.InvariantCulture);
        }).ToArray();
    }

    private static async Task<DailyPuzzleData> Puzzle(AppDbContext db, string game, DateOnly? date = null) =>
        JsonSerializer.Deserialize<DailyPuzzleData>((await db.DailyGamePuzzles
            .SingleAsync(row => row.Game == game && row.Date == (date ?? Day))).DataJson)!;

    private AppDbContext Open() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
    private static DailyGameMove Move(int version, string? word = null, string[]? tokens = null) =>
        new(Day, version, Guid.NewGuid(), word, tokens);
    private static DailyGameRound Ok(IActionResult result) => Assert.IsType<DailyGameRound>(Assert.IsType<OkObjectResult>(result).Value);

    private DailyGamesController Controller(AppDbContext db, Guid subject)
    {
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", subject.ToString())], "test")) };
        context.Request.Headers["X-LUP-Daily-Subject"] = subject.ToString();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["DailyGames:ScheduleKey"] = "daily-game-test" }).Build();
        return new DailyGamesController(db, _clock, configuration) { ControllerContext = new ControllerContext { HttpContext = context } };
    }

    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        internal DateTimeOffset Now = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class SaveRace : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _ready;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _ready) == 2) _gate.TrySetResult();
            await _gate.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            return result;
        }
    }
}
