using System.Security.Claims;
using System.Text.Json;
using Mercantec.Tech.Api.Arcade;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed class ArcadeGamesTests : IAsyncLifetime
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly Clock clock = new(new DateTimeOffset(2026, 12, 4, 17, 0, 0, TimeSpan.Zero));
    private static readonly ArcadeGameFinish Drops = new(LogoStackReplay.RulesVersion, 0,
        Enumerable.Repeat(new ArcadeGameInput(0, "drop"), 8).ToArray());

    public async Task InitializeAsync()
    {
        SQLitePCL.Batteries_V2.Init();
        await connection.OpenAsync();
        await using var db = Open();
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync() => await connection.DisposeAsync();
    private AppDbContext Open() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);

    [Theory]
    [InlineData("stack")]
    [InlineData("breaker")]
    [InlineData("cake")]
    public async Task PersonalBestHasItsTrueRankEvenOutsideTopTenAndNeverContainsAnotherPupilsPrivateRow(string game)
    {
        await using var db = Open();
        var subjects = Enumerable.Range(0, 12).Select(_ => Guid.NewGuid()).ToArray();
        for (var index = 0; index < subjects.Length; index++)
        {
            db.ProfileNames.Add(new() { UserSub = subjects[index], DisplayName = "Elev " + index });
            db.ArcadeGameRuns.Add(Published(subjects[index], game, 1000 - index * 10, 1000 + index));
        }
        db.ArcadeGameRuns.Add(Published(subjects[11], game, 1, 1));
        await db.SaveChangesAsync();
        var board = Ok<ArcadeGameLeaderboard>(await Controller(db, subjects[11]).Leaderboard(game, default));
        Assert.Equal(10, board.Points.Count);
        Assert.DoesNotContain(board.Points, row => row.IsMe);
        Assert.NotNull(board.Me);
        Assert.True(board.Me.IsMe);
        Assert.Equal(12, board.Me.Rank);
        Assert.Equal(890, board.Me.Score);
        Assert.Equal("Elev 11", board.Me.DisplayName);
        var outsider = Ok<ArcadeGameLeaderboard>(await Controller(db, Guid.NewGuid()).Leaderboard(game, default));
        Assert.Null(outsider.Me);
    }

    [Theory]
    [InlineData("stack")]
    [InlineData("breaker")]
    [InlineData("cake")]
    public async Task GamesRequireAuthenticationAndExpectedAccountHeadersForWrites(string game)
    {
        await using var db = Open();
        var subject = Guid.NewGuid();
        var controller = Controller(db, subject);
        controller.HttpContext.User = new ClaimsPrincipal();
        Assert.IsType<UnauthorizedResult>(await controller.Leaderboard(game, default));
        Assert.IsType<UnauthorizedResult>(await controller.Start(game, default));
        Assert.IsType<UnauthorizedResult>(await controller.Finish(game, Guid.NewGuid(), Drops, default));
        controller = Controller(db, subject);
        controller.Request.Headers.Remove(ProfileNameRules.SubjectHeader);
        Assert.IsType<ConflictObjectResult>(await controller.Start(game, default));
        Assert.IsType<ConflictObjectResult>(await controller.Finish(game, Guid.NewGuid(), Drops, default));
        Assert.IsType<OkObjectResult>(await controller.Leaderboard(game, default));
        controller.Request.Headers[ProfileNameRules.SubjectHeader] = Guid.NewGuid().ToString();
        Assert.IsType<ConflictObjectResult>(await controller.Leaderboard(game, default));
        Assert.IsType<ConflictObjectResult>(await controller.Start(game, default));
    }

    [Theory]
    [InlineData("stack")]
    [InlineData("breaker")]
    [InlineData("cake")]
    public async Task StartIssuesSeparateServerChallengesWithoutPublishingOrRequiringAName(string game)
    {
        await using var db = Open();
        var subject = Guid.NewGuid();
        var controller = Controller(db, subject);
        var first = Ok<ArcadeGameStart>(await controller.Start(game, default));
        var second = Ok<ArcadeGameStart>(await controller.Start(game, default));
        Assert.NotEqual(first.Id, second.Id);
        Assert.NotEqual(Guid.Empty, first.Id);
        Assert.Equal(ArcadeGameReplay.Version(game), first.RulesVersion);
        Assert.Equal(clock.Now.AddHours(2), first.ExpiresAt);
        Assert.All(await db.ArcadeGameRuns.AsNoTracking().ToArrayAsync(), run =>
        {
            Assert.Equal(subject, run.UserSub);
            Assert.Equal(game, run.Game);
            Assert.Null(run.CompletedAtUtc);
            Assert.Null(run.Score);
            Assert.Null(run.PublishedProfileSub);
        });
        Assert.Empty(Ok<ArcadeGameLeaderboard>(await controller.Leaderboard(game, default)).Points);
        Assert.IsType<NotFoundResult>(await controller.Start("unknown", default));
    }

    [Fact]
    public async Task ExplicitSaveRecomputesTheResultAndMatchingRetriesRemainIdempotentAfterExpiry()
    {
        var subject = Guid.NewGuid();
        Guid runId;
        await using (var db = Open())
        {
            db.ProfileNames.Add(new() { UserSub = subject, DisplayName = "Vera" });
            var run = Pending(subject);
            db.ArcadeGameRuns.Add(run);
            await db.SaveChangesAsync();
            runId = run.Id;
            var result = Ok<ArcadeGameResult>(await Controller(db, subject).Finish("stack", runId, Drops, default));
            Assert.Equal(new(160, 0, 1), result);
            var saved = await db.ArcadeGameRuns.AsNoTracking().SingleAsync();
            Assert.Equal((160, 0L, 1), (saved.Score, saved.DurationMs, saved.Level));
            Assert.Equal(subject, saved.PublishedProfileSub);
            Assert.Equal(clock.Now, saved.CompletedAtUtc);
            Assert.Equal(64, saved.ReplayHash!.Length);
        }
        clock.Now = clock.Now.AddHours(3);
        await using (var db = Open())
        {
            var controller = Controller(db, subject);
            Assert.Equal(new(160, 0, 1), Ok<ArcadeGameResult>(await controller.Finish("stack", runId, Drops, default)));
            Assert.IsType<ConflictObjectResult>(await controller.Finish("stack", runId, Drops with { Steps = 1 }, default));
            var entry = Assert.Single(Ok<ArcadeGameLeaderboard>(await controller.Leaderboard("stack", default)).Points);
            Assert.Equal(("Vera", 160, 0L, 1, true), (entry.DisplayName, entry.Score, entry.DurationMs, entry.Level, entry.IsMe));
        }
    }

    [Fact]
    public async Task AnotherAccountOrGameCannotPublishTheRunAndTheLeaderboardExposesNoInternalIdentifiers()
    {
        await using var db = Open();
        var subject = Guid.NewGuid(); var other = Guid.NewGuid();
        db.ProfileNames.Add(new() { UserSub = subject, DisplayName = "Maja" });
        var run = Pending(subject);
        db.ArcadeGameRuns.Add(run);
        await db.SaveChangesAsync();
        Assert.IsType<NotFoundObjectResult>(await Controller(db, other).Finish("stack", run.Id, Drops, default));
        Assert.IsType<NotFoundObjectResult>(await Controller(db, subject).Finish("breaker", run.Id, Drops, default));
        Assert.IsType<OkObjectResult>(await Controller(db, subject).Finish("stack", run.Id, Drops, default));
        var json = JsonSerializer.Serialize(Ok<ArcadeGameLeaderboard>(await Controller(db, other).Leaderboard("stack", default)));
        Assert.DoesNotContain(subject.ToString(), json);
        Assert.DoesNotContain(other.ToString(), json);
        Assert.DoesNotContain("UserSub", json);
        Assert.DoesNotContain("Seed", json);
        Assert.DoesNotContain("ReplayHash", json);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("mail@example.dk")]
    [InlineData(" ")]
    public async Task PublishingRequiresAValidProfileName(string? name)
    {
        await using var db = Open();
        var subject = Guid.NewGuid();
        if (name is not null) db.ProfileNames.Add(new() { UserSub = subject, DisplayName = name });
        var run = Pending(subject);
        db.ArcadeGameRuns.Add(run);
        await db.SaveChangesAsync();
        Assert.IsType<UnprocessableEntityObjectResult>(await Controller(db, subject).Finish("stack", run.Id, Drops, default));
        Assert.Null((await db.ArcadeGameRuns.AsNoTracking().SingleAsync()).CompletedAtUtc);
    }

    [Fact]
    public async Task ExpiryRuleVersionTimingAndIncompleteReplaysAreRejectedWithoutConsumingTheRun()
    {
        await using var db = Open();
        var subject = Guid.NewGuid();
        db.ProfileNames.Add(new() { UserSub = subject, DisplayName = "Bo" });
        var expired = Pending(subject); expired.ExpiresAtUtc = clock.Now;
        var old = Pending(subject); old.RulesVersion = "old-version";
        var fast = Pending(subject); fast.CreatedAtUtc = clock.Now; fast.Seed = uint.MaxValue;
        db.ArcadeGameRuns.AddRange(expired, old, fast);
        await db.SaveChangesAsync();
        var controller = Controller(db, subject);
        var gone = Assert.IsType<ObjectResult>(await controller.Finish("stack", expired.Id, Drops, default));
        Assert.Equal(StatusCodes.Status410Gone, gone.StatusCode);
        Assert.IsType<BadRequestObjectResult>(await controller.Finish("stack", old.Id, Drops, default));
        var gravity = new ArcadeGameFinish(LogoStackReplay.RulesVersion, 3520, []);
        Assert.IsType<UnprocessableEntityObjectResult>(await controller.Finish("stack", fast.Id, gravity, default));
        Assert.IsType<BadRequestObjectResult>(await controller.Finish("stack", fast.Id, gravity with { Steps = 1 }, default));
        Assert.All(await db.ArcadeGameRuns.AsNoTracking().ToArrayAsync(), run => Assert.Null(run.CompletedAtUtc));
        clock.Now = clock.Now.AddMilliseconds(70400);
        Assert.Equal(new(0, 70400, 1), Ok<ArcadeGameResult>(await controller.Finish("stack", fast.Id, gravity, default)));
    }

    [Fact]
    public async Task BoardsRankEachPupilsBestRunByPointsThenTimeIndependentlyForEachGame()
    {
        await using var db = Open();
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var c = Guid.NewGuid();
        db.ProfileNames.AddRange(new ProfileName { UserSub = a, DisplayName = "Samme navn" },
            new() { UserSub = b, DisplayName = "Samme navn" }, new() { UserSub = c, DisplayName = "C" });
        db.ArcadeGameRuns.AddRange(Published(a, "stack", 100, 1000), Published(a, "stack", 200, 3000),
            Published(a, "stack", 200, 2000), Published(b, "stack", 200, 2000), Published(c, "stack", 100, 500),
            Published(a, "breaker", 800, 700), Published(c, "breaker", 900, 600));
        var unfinished = Pending(a); unfinished.Score = 99999;
        db.ArcadeGameRuns.Add(unfinished);
        await db.SaveChangesAsync();
        var stack = Ok<ArcadeGameLeaderboard>(await Controller(db, a).Leaderboard("stack", default));
        Assert.Equal([1, 1, 3], stack.Points.Select(row => row.Rank));
        Assert.Equal([200, 200, 100], stack.Points.Select(row => row.Score));
        Assert.Equal([2000L, 2000L, 500L], stack.Points.Select(row => row.DurationMs));
        Assert.Single(stack.Points, row => row.IsMe);
        Assert.Equal(2, stack.Points.Count(row => row.DisplayName == "Samme navn"));
        var breaker = Ok<ArcadeGameLeaderboard>(await Controller(db, a).Leaderboard("breaker", default));
        Assert.Equal([900, 800], breaker.Points.Select(row => row.Score));
    }

    [Fact]
    public async Task BoardsLimitToTenAndHideInvalidNamesOldRulesAndIncompleteResults()
    {
        await using var db = Open();
        for (var i = 0; i < 12; i++)
        {
            var subject = Guid.NewGuid();
            db.ProfileNames.Add(new() { UserSub = subject, DisplayName = "Elev " + i });
            db.ArcadeGameRuns.Add(Published(subject, "stack", 100, 1000 + i));
        }
        var invalidName = Guid.NewGuid(); var old = Guid.NewGuid();
        db.ProfileNames.AddRange(new ProfileName { UserSub = invalidName, DisplayName = "mail@example.dk" },
            new() { UserSub = old, DisplayName = "Gammel" });
        db.ArcadeGameRuns.Add(Published(invalidName, "stack", 99999, 1));
        var oldRun = Published(old, "stack", 99999, 1); oldRun.RulesVersion = "old-version";
        db.ArcadeGameRuns.Add(oldRun);
        await db.SaveChangesAsync();
        var board = Ok<ArcadeGameLeaderboard>(await Controller(db, Guid.NewGuid()).Leaderboard("stack", default));
        Assert.Equal(10, board.Points.Count);
        Assert.Equal(Enumerable.Range(1, 10), board.Points.Select(row => row.Rank));
        Assert.All(board.Points, row => Assert.DoesNotContain('@', row.DisplayName));
    }

    [Fact]
    public async Task RemovingAProfileRemovesPublishedScoresAndStartCleansOnlyOwnExpiredChallengesForThatGame()
    {
        await using var db = Open();
        var subject = Guid.NewGuid(); var other = Guid.NewGuid();
        db.ProfileNames.Add(new() { UserSub = subject, DisplayName = "Vera" });
        var published = Published(subject, "stack", 100, 100);
        var ownExpired = Pending(subject); ownExpired.ExpiresAtUtc = clock.Now.AddMinutes(-1);
        var otherExpired = Pending(other); otherExpired.ExpiresAtUtc = clock.Now.AddMinutes(-1);
        var otherGame = Pending(subject, "breaker"); otherGame.ExpiresAtUtc = clock.Now.AddMinutes(-1);
        db.ArcadeGameRuns.AddRange(published, ownExpired, otherExpired, otherGame);
        await db.SaveChangesAsync();
        Assert.IsType<OkObjectResult>(await Controller(db, subject).Start("stack", default));
        Assert.False(await db.ArcadeGameRuns.AsNoTracking().AnyAsync(row => row.Id == ownExpired.Id));
        Assert.True(await db.ArcadeGameRuns.AsNoTracking().AnyAsync(row => row.Id == otherExpired.Id));
        Assert.True(await db.ArcadeGameRuns.AsNoTracking().AnyAsync(row => row.Id == otherGame.Id));
        await db.ProfileNames.Where(profile => profile.UserSub == subject).ExecuteDeleteAsync();
        Assert.False(await db.ArcadeGameRuns.AsNoTracking().AnyAsync(row => row.Id == published.Id));
        Assert.Empty(Ok<ArcadeGameLeaderboard>(await Controller(db, subject).Leaderboard("stack", default)).Points);
    }

    [Fact]
    public async Task PrivacyExportContainsOnlyOwnGenericRunsWithoutTheReplayHashOrSeed()
    {
        await using var db = Open();
        var subject = Guid.NewGuid();
        var own = Pending(subject); var other = Pending(Guid.NewGuid(), "breaker");
        db.ArcadeGameRuns.AddRange(own, other);
        await db.SaveChangesAsync();
        var controller = new PrivacyController(db) { ControllerContext = Controller(db, subject).ControllerContext };
        var export = Assert.IsType<FileContentResult>(await controller.Export(default));
        using var document = JsonDocument.Parse(export.FileContents);
        var row = Assert.Single(document.RootElement.GetProperty("PlatformRecords").GetProperty("arcadeGameRuns").EnumerateArray());
        Assert.Equal(own.Id, row.GetProperty("Id").GetGuid());
        Assert.Equal("stack", row.GetProperty("Game").GetString());
        Assert.False(row.TryGetProperty("ReplayHash", out _));
        Assert.False(row.TryGetProperty("Seed", out _));
        Assert.DoesNotContain(other.Id.ToString(), System.Text.Encoding.UTF8.GetString(export.FileContents));
    }

    [Fact]
    public async Task CakePublishesOnlyItsVerifiedResultAndRetryCannotDuplicateOrReplaceIt()
    {
        await using var db = Open();
        var subject = Guid.NewGuid(); var other = Guid.NewGuid();
        db.ProfileNames.AddRange(new ProfileName { UserSub = subject, DisplayName = "Kage Vera" },
            new() { UserSub = other, DisplayName = "Kage Bo" });
        var run = Pending(subject, "cake");
        db.ArcadeGameRuns.AddRange(run, Published(other, "cake", 20, 2000), Published(subject, "stack", 9999, 0));
        await db.SaveChangesAsync();
        var replay = new ArcadeGameFinish(BirthdayCakeReplay.RulesVersion, 0,
            [new(0, "drop"), new(0, "drop")]);
        Assert.IsType<NotFoundObjectResult>(await Controller(db, other).Finish("cake", run.Id, replay, default));
        Assert.IsType<NotFoundObjectResult>(await Controller(db, subject).Finish("stack", run.Id, replay, default));
        var controller = Controller(db, subject);
        Assert.Equal(new(10, 0, 1), Ok<ArcadeGameResult>(await controller.Finish("cake", run.Id, replay, default)));
        Assert.Equal(new(10, 0, 1), Ok<ArcadeGameResult>(await controller.Finish("cake", run.Id, replay, default)));
        Assert.IsType<ConflictObjectResult>(await controller.Finish("cake", run.Id, replay with { Steps = 1 }, default));
        var board = Ok<ArcadeGameLeaderboard>(await controller.Leaderboard("cake", default));
        Assert.Equal([20, 10], board.Points.Select(row => row.Score));
        Assert.Equal(("Kage Vera", 2, 1), (board.Me!.DisplayName, board.Me.Rank, board.Me.Level));
        Assert.Equal(2, await db.ArcadeGameRuns.AsNoTracking().CountAsync(row => row.Game == "cake"));
        var saved = await db.ArcadeGameRuns.AsNoTracking().SingleAsync(row => row.Id == run.Id);
        Assert.Equal((10, 0L, 1), (saved.Score, saved.DurationMs, saved.Level));
        Assert.Equal(subject, saved.PublishedProfileSub);
        Assert.Equal(BirthdayCakeReplay.RulesVersion, saved.RulesVersion);
    }

    [Fact]
    public async Task CakeRejectsUnfinishedOrWrongRulesAndTooFastReplayWithoutConsumingTheRun()
    {
        await using var db = Open();
        var subject = Guid.NewGuid();
        db.ProfileNames.Add(new() { UserSub = subject, DisplayName = "Kage Ada" });
        var run = Pending(subject, "cake"); run.CreatedAtUtc = clock.Now;
        db.ArcadeGameRuns.Add(run); await db.SaveChangesAsync();
        var controller = Controller(db, subject);
        var incomplete = new ArcadeGameFinish(BirthdayCakeReplay.RulesVersion, 0, [new(0, "drop")]);
        Assert.IsType<BadRequestObjectResult>(await controller.Finish("cake", run.Id, incomplete, default));
        Assert.IsType<BadRequestObjectResult>(await controller.Finish("cake", run.Id, incomplete with { RulesVersion = "old-version" }, default));
        var timed = new ArcadeGameFinish(BirthdayCakeReplay.RulesVersion, 300, [new(0, "drop"), new(300, "drop")]);
        Assert.IsType<UnprocessableEntityObjectResult>(await controller.Finish("cake", run.Id, timed, default));
        Assert.Null((await db.ArcadeGameRuns.AsNoTracking().SingleAsync()).CompletedAtUtc);
        clock.Now = clock.Now.AddSeconds(6);
        Assert.Equal(new(10, 6000, 1), Ok<ArcadeGameResult>(await controller.Finish("cake", run.Id, timed, default)));
    }

    private ArcadeGameRun Pending(Guid subject, string game = "stack") => new()
    {
        Id = Guid.NewGuid(), UserSub = subject, Game = game, Seed = 42,
        RulesVersion = ArcadeGameReplay.Version(game)!, CreatedAtUtc = clock.Now.AddHours(-1), ExpiresAtUtc = clock.Now.AddHours(1)
    };

    private ArcadeGameRun Published(Guid subject, string game, int score, long duration)
    {
        var run = Pending(subject, game);
        run.PublishedProfileSub = subject; run.CompletedAtUtc = clock.Now;
        run.Score = score; run.DurationMs = duration; run.Level = 1; run.ReplayHash = new string('A', 64);
        return run;
    }

    private ArcadeGamesController Controller(AppDbContext db, Guid subject)
    {
        var controller = new ArcadeGamesController(db, clock)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", subject.ToString())], "test"))
            }}
        };
        controller.Request.Headers[ProfileNameRules.SubjectHeader] = subject.ToString();
        return controller;
    }

    private static T Ok<T>(IActionResult result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);
    private sealed class Clock(DateTimeOffset instant) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = instant;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
