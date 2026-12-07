using System.Reflection;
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

public sealed class ArcadeSnakeTests : IAsyncLifetime
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly Clock clock = new(new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero));
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly ArcadeSnakeFinish Wall = new("logo-colors-1", 10, []);

    public async Task InitializeAsync()
    {
        SQLitePCL.Batteries_V2.Init();
        await connection.OpenAsync();
        await using var db = Open();
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync() => await connection.DisposeAsync();
    private AppDbContext Open() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);

    [Fact]
    public async Task PersonalBestKeepsItsRankBeyondTopTenWithoutExposingOtherUnlistedPupils()
    {
        await using var db = Open();
        var subjects = Enumerable.Range(0, 12).Select(_ => Guid.NewGuid()).ToArray();
        for (var index = 0; index < subjects.Length; index++)
        {
            db.ProfileNames.Add(new() { UserSub = subjects[index], DisplayName = "Elev " + index });
            db.ArcadeSnakeRuns.Add(Published(subjects[index], 1000 - index * 10, 1000 + index, false));
        }
        db.ArcadeSnakeRuns.Add(Published(subjects[11], 1, 1, false));
        await db.SaveChangesAsync();
        var board = Ok<ArcadeSnakeLeaderboard>(await Controller(db, subjects[11]).Leaderboard(default));
        Assert.Equal(10, board.Points.Count);
        Assert.DoesNotContain(board.Points, row => row.IsMe);
        Assert.NotNull(board.Me);
        Assert.True(board.Me.IsMe);
        Assert.Equal(12, board.Me.Rank);
        Assert.Equal(890, board.Me.Score);
        Assert.Equal("Elev 11", board.Me.DisplayName);
        Assert.Null(Ok<ArcadeSnakeLeaderboard>(await Controller(db, Guid.NewGuid()).Leaderboard(default)).Me);
    }

    [Fact]
    public void ServerReplaysMatchTheJavaScriptGoldenFixturesIncludingFullColoredLogoWin()
    {
        var cases = Fixtures().Cases;
        Assert.Equal(3, cases.Length);
        Assert.Contains(cases, fixture => fixture.Expected.Won);
        Assert.Contains(cases, fixture => fixture.Expected.Score > 0 && !fixture.Expected.Won);
        foreach (var fixture in cases)
        {
            Assert.True(SnakeReplay.TryReplay(fixture.Seed, fixture.Replay, out var actual), fixture.Name);
            Assert.Equal(new ArcadeSnakeResult(fixture.Expected.Score, fixture.Expected.DurationMs, fixture.Expected.Won), actual);
        }
    }

    [Fact]
    public async Task AllEndpointsRequireAnAuthenticatedSubjectAndWritesRequireTheExpectedAccountHeader()
    {
        await using var db = Open();
        var subject = Guid.NewGuid();
        var controller = Controller(db, subject);
        controller.HttpContext.User = new ClaimsPrincipal();
        Assert.IsType<UnauthorizedResult>(await controller.Leaderboard(default));
        Assert.IsType<UnauthorizedResult>(await controller.Start(default));
        Assert.IsType<UnauthorizedResult>(await controller.Finish(Guid.NewGuid(), Wall, default));
        controller = Controller(db, subject);
        controller.Request.Headers.Remove(ProfileNameRules.SubjectHeader);
        Assert.IsType<ConflictObjectResult>(await controller.Start(default));
        Assert.IsType<ConflictObjectResult>(await controller.Finish(Guid.NewGuid(), Wall, default));
        Assert.IsType<OkObjectResult>(await controller.Leaderboard(default));
        controller.Request.Headers[ProfileNameRules.SubjectHeader] = Guid.NewGuid().ToString();
        Assert.IsType<ConflictObjectResult>(await controller.Leaderboard(default));
        Assert.IsType<ConflictObjectResult>(await controller.Start(default));
    }

    [Fact]
    public async Task StartingWithoutAProfileIssuesServerChallengesWithoutPublishingAnyScore()
    {
        await using var db = Open();
        var subject = Guid.NewGuid();
        var controller = Controller(db, subject);
        var first = Ok<ArcadeSnakeStart>(await controller.Start(default));
        var second = Ok<ArcadeSnakeStart>(await controller.Start(default));
        Assert.NotEqual(Guid.Empty, first.Id);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(SnakeReplay.RulesVersion, first.RulesVersion);
        Assert.Equal(clock.Now.AddHours(2), first.ExpiresAt);
        Assert.All(await db.ArcadeSnakeRuns.AsNoTracking().ToArrayAsync(), run =>
        {
            Assert.Equal(subject, run.UserSub);
            Assert.Null(run.CompletedAtUtc);
            Assert.Null(run.PublishedProfileSub);
            Assert.Null(run.Score);
        });
        var board = Ok<ArcadeSnakeLeaderboard>(await controller.Leaderboard(default));
        Assert.Empty(board.Points);
        Assert.Empty(board.Times);
    }

    [Fact]
    public async Task ExplicitSavePersistsOnlyTheRecomputedResultAndIdenticalRetriesAreIdempotentAfterExpiry()
    {
        var subject = Guid.NewGuid();
        Guid runId;
        await using (var db = Open())
        {
            db.ProfileNames.Add(new() { UserSub = subject, DisplayName = "Vera" });
            var run = Pending(subject);
            db.ArcadeSnakeRuns.Add(run);
            await db.SaveChangesAsync();
            runId = run.Id;
            var controller = Controller(db, subject);
            var saved = Ok<ArcadeSnakeResult>(await controller.Finish(runId, Wall, default));
            Assert.Equal(new(0, 1800, false), saved);
            var stored = await db.ArcadeSnakeRuns.AsNoTracking().SingleAsync();
            Assert.Equal(0, stored.Score);
            Assert.Equal(1800L, stored.DurationMs);
            Assert.Equal(false, stored.Won);
            Assert.Equal(subject, stored.PublishedProfileSub);
            Assert.Equal(clock.Now, stored.CompletedAtUtc);
            Assert.Equal(64, stored.ReplayHash!.Length);
        }
        clock.Now = clock.Now.AddHours(3);
        await using (var db = Open())
        {
            var controller = Controller(db, subject);
            Assert.Equal(new(0, 1800, false), Ok<ArcadeSnakeResult>(await controller.Finish(runId, Wall, default)));
            var different = new ArcadeSnakeFinish(SnakeReplay.RulesVersion, 11, [new(0, "up")]);
            Assert.IsType<ConflictObjectResult>(await controller.Finish(runId, different, default));
            Assert.Single(await db.ArcadeSnakeRuns.ToArrayAsync());
            var entry = Assert.Single(Ok<ArcadeSnakeLeaderboard>(await controller.Leaderboard(default)).Points);
            Assert.Equal(("Vera", 0, 1800L, true), (entry.DisplayName, entry.Score, entry.DurationMs, entry.IsMe));
        }
    }

    [Fact]
    public async Task ARunCannotBeSubmittedByAnotherAccountAndThePublicBoardContainsNoSubjectIdentifiers()
    {
        await using var db = Open();
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        db.ProfileNames.Add(new() { UserSub = owner, DisplayName = "Maja" });
        var run = Pending(owner);
        db.ArcadeSnakeRuns.Add(run);
        await db.SaveChangesAsync();
        Assert.IsType<NotFoundObjectResult>(await Controller(db, other).Finish(run.Id, Wall, default));
        Assert.IsType<OkObjectResult>(await Controller(db, owner).Finish(run.Id, Wall, default));
        var json = JsonSerializer.Serialize(Ok<ArcadeSnakeLeaderboard>(await Controller(db, other).Leaderboard(default)), Json);
        Assert.DoesNotContain(owner.ToString(), json);
        Assert.DoesNotContain(other.ToString(), json);
        Assert.DoesNotContain("userSub", json);
        Assert.DoesNotContain("seed", json);
        Assert.DoesNotContain("replayHash", json);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("elev@example.dk")]
    [InlineData(" ")]
    public async Task SavingRequiresAValidNonEmailProfileName(string? name)
    {
        await using var db = Open();
        var subject = Guid.NewGuid();
        if (name is not null) db.ProfileNames.Add(new() { UserSub = subject, DisplayName = name });
        var run = Pending(subject);
        db.ArcadeSnakeRuns.Add(run);
        await db.SaveChangesAsync();
        Assert.IsType<UnprocessableEntityObjectResult>(await Controller(db, subject).Finish(run.Id, Wall, default));
        Assert.Null((await db.ArcadeSnakeRuns.AsNoTracking().SingleAsync()).CompletedAtUtc);
        Assert.Empty(Ok<ArcadeSnakeLeaderboard>(await Controller(db, subject).Leaderboard(default)).Points);
    }

    [Fact]
    public async Task ExpiryRuleVersionAndUnrealisticallyFastReplaysAreRejectedWithoutConsumingTheRun()
    {
        await using var db = Open();
        var subject = Guid.NewGuid();
        db.ProfileNames.Add(new() { UserSub = subject, DisplayName = "Bo" });
        var expired = Pending(subject); expired.ExpiresAtUtc = clock.Now;
        var wrongRules = Pending(subject); wrongRules.RulesVersion = "old-version";
        var fast = Pending(subject); fast.CreatedAtUtc = clock.Now;
        db.ArcadeSnakeRuns.AddRange(expired, wrongRules, fast);
        await db.SaveChangesAsync();
        var controller = Controller(db, subject);
        var gone = Assert.IsType<ObjectResult>(await controller.Finish(expired.Id, Wall, default));
        Assert.Equal(StatusCodes.Status410Gone, gone.StatusCode);
        Assert.IsType<BadRequestObjectResult>(await controller.Finish(wrongRules.Id, Wall, default));
        var fixture = Fixtures().Cases.Single(fixture => fixture.Name == "three-foods-then-wall");
        Assert.IsType<UnprocessableEntityObjectResult>(await controller.Finish(fast.Id, fixture.Replay, default));
        Assert.All(await db.ArcadeSnakeRuns.AsNoTracking().ToArrayAsync(), run => Assert.Null(run.CompletedAtUtc));
        clock.Now = clock.Now.AddMilliseconds(fixture.Expected.DurationMs);
        Assert.Equal(new(30, 79624, false), Ok<ArcadeSnakeResult>(await controller.Finish(fast.Id, fixture.Replay, default)));
    }

    [Fact]
    public void ReplaysRejectIncompleteImpossibleOversizedAndNonCanonicalInputs()
    {
        ArcadeSnakeFinish[] invalid =
        [
            new(SnakeReplay.RulesVersion, 1, []),
            new(SnakeReplay.RulesVersion, 11, []),
            new(SnakeReplay.RulesVersion, 0, []),
            new(SnakeReplay.RulesVersion, SnakeReplay.MaxSteps + 1, []),
            new("old-version", 10, []),
            new(SnakeReplay.RulesVersion, 10, null!),
            new(SnakeReplay.RulesVersion, 10, [new(0, "left")]),
            new(SnakeReplay.RulesVersion, 10, [new(0, "right")]),
            new(SnakeReplay.RulesVersion, 10, [new(-1, "up")]),
            new(SnakeReplay.RulesVersion, 10, [new(10, "up")]),
            new(SnakeReplay.RulesVersion, 10, [new(0, "diagonal")]),
            new(SnakeReplay.RulesVersion, 10, [new(0, "up"), new(0, "down")]),
            new(SnakeReplay.RulesVersion, 10, [new(2, "up"), new(1, "right")]),
            new(SnakeReplay.RulesVersion, 10, Enumerable.Repeat(new ArcadeSnakeTurn(0, "up"), SnakeReplay.MaxTurns + 1).ToArray())
        ];
        Assert.All(invalid, replay => Assert.False(SnakeReplay.TryReplay(42, replay, out _)));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ArcadeSnakeFinish>(
            "{\"rulesVersion\":\"logo-colors-1\",\"steps\":10,\"turns\":[],\"score\":99999}", Json));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ArcadeSnakeFinish>(
            "{\"rulesVersion\":\"logo-colors-1\",\"steps\":10,\"turns\":[],\"userSub\":\"someone-else\"}", Json));
    }

    [Fact]
    public async Task EachLeaderboardUsesItsOwnBestRunPerPupilWithCorrectTieBreaksAndOnlyWinsInTimes()
    {
        await using var db = Open();
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var c = Guid.NewGuid(); var d = Guid.NewGuid();
        db.ProfileNames.AddRange(new ProfileName { UserSub = a, DisplayName = "Samme navn" },
            new() { UserSub = b, DisplayName = "Samme navn" }, new() { UserSub = c, DisplayName = "C" }, new() { UserSub = d, DisplayName = "D" });
        db.ArcadeSnakeRuns.AddRange(Published(a, 690, 500, false), Published(a, 690, 2000, true), Published(a, 690, 1800, true),
            Published(b, 690, 1800, true), Published(c, 690, 1700, false), Published(d, 680, 10, false));
        var pending = Pending(a); pending.Score = 99999;
        db.ArcadeSnakeRuns.Add(pending);
        await db.SaveChangesAsync();
        var board = Ok<ArcadeSnakeLeaderboard>(await Controller(db, a).Leaderboard(default));
        Assert.Equal([1, 1, 3, 4], board.Points.Select(row => row.Rank));
        Assert.Equal([true, true, false, false], board.Points.Select(row => row.Won));
        Assert.Equal([1800L, 1800L, 1700L, 10L], board.Points.Select(row => row.DurationMs));
        Assert.Equal(2, board.Times.Count);
        Assert.All(board.Times, row => Assert.True(row.Won));
        Assert.Equal([1, 1], board.Times.Select(row => row.Rank));
        Assert.Single(board.Points, row => row.IsMe);
        Assert.Equal(2, board.Points.Count(row => row.DisplayName == "Samme navn"));
    }

    [Fact]
    public async Task LeaderboardsAreLimitedToTenAndHideInvalidNamesAndOtherRulesVersions()
    {
        await using var db = Open();
        var subject = Guid.NewGuid();
        for (var i = 0; i < 12; i++)
        {
            var player = Guid.NewGuid();
            db.ProfileNames.Add(new() { UserSub = player, DisplayName = "Elev " + i });
            db.ArcadeSnakeRuns.Add(Published(player, 690, 1000 + i, true));
        }
        db.ProfileNames.AddRange(new ProfileName { UserSub = subject, DisplayName = "mail@example.dk" },
            new() { UserSub = Guid.Empty, DisplayName = "Gammel version" });
        db.ArcadeSnakeRuns.Add(Published(subject, 99999, 1, true));
        var old = Published(Guid.Empty, 99999, 1, true); old.RulesVersion = "old-version";
        db.ArcadeSnakeRuns.Add(old);
        await db.SaveChangesAsync();
        var board = Ok<ArcadeSnakeLeaderboard>(await Controller(db, subject).Leaderboard(default));
        Assert.Equal(10, board.Points.Count);
        Assert.Equal(10, board.Times.Count);
        Assert.Equal(Enumerable.Range(1, 10), board.Times.Select(row => row.Rank));
        Assert.All(board.Points.Concat(board.Times), row => Assert.DoesNotContain('@', row.DisplayName));
    }

    [Fact]
    public async Task RemovingAProfileRemovesPublishedScoresAndStartingCleansOnlyOwnExpiredUnpublishedChallenges()
    {
        await using var db = Open();
        var subject = Guid.NewGuid(); var other = Guid.NewGuid();
        db.ProfileNames.Add(new() { UserSub = subject, DisplayName = "Vera" });
        var run = Pending(subject);
        var ownExpired = Pending(subject); ownExpired.ExpiresAtUtc = clock.Now.AddMinutes(-1);
        var otherExpired = Pending(other); otherExpired.ExpiresAtUtc = clock.Now.AddMinutes(-1);
        db.ArcadeSnakeRuns.AddRange(run, ownExpired, otherExpired);
        await db.SaveChangesAsync();
        Assert.IsType<OkObjectResult>(await Controller(db, subject).Finish(run.Id, Wall, default));
        Assert.IsType<OkObjectResult>(await Controller(db, subject).Start(default));
        Assert.False(await db.ArcadeSnakeRuns.AsNoTracking().AnyAsync(row => row.Id == ownExpired.Id));
        Assert.True(await db.ArcadeSnakeRuns.AsNoTracking().AnyAsync(row => row.Id == otherExpired.Id));
        await db.ProfileNames.Where(profile => profile.UserSub == subject).ExecuteDeleteAsync();
        Assert.False(await db.ArcadeSnakeRuns.AsNoTracking().AnyAsync(row => row.Id == run.Id));
        Assert.Empty(Ok<ArcadeSnakeLeaderboard>(await Controller(db, subject).Leaderboard(default)).Points);
    }

    [Fact]
    public async Task PrivacyExportContainsOnlyOwnArcadeRunsWithoutInternalReplayHash()
    {
        await using var db = Open();
        var subject = Guid.NewGuid();
        var own = Pending(subject); var other = Pending(Guid.NewGuid());
        db.ArcadeSnakeRuns.AddRange(own, other);
        await db.SaveChangesAsync();
        var controller = new PrivacyController(db) { ControllerContext = Controller(db, subject).ControllerContext };
        var export = Assert.IsType<FileContentResult>(await controller.Export(default));
        using var document = JsonDocument.Parse(export.FileContents);
        var runs = document.RootElement.GetProperty("PlatformRecords").GetProperty("arcadeSnakeRuns");
        var row = Assert.Single(runs.EnumerateArray());
        Assert.Equal(own.Id, row.GetProperty("Id").GetGuid());
        Assert.False(row.TryGetProperty("ReplayHash", out _));
        Assert.DoesNotContain(other.Id.ToString(), System.Text.Encoding.UTF8.GetString(export.FileContents));
    }

    private ArcadeSnakeRun Pending(Guid subject) => new()
    {
        Id = Guid.NewGuid(), UserSub = subject, Seed = 42, RulesVersion = SnakeReplay.RulesVersion,
        CreatedAtUtc = clock.Now.AddHours(-1), ExpiresAtUtc = clock.Now.AddHours(1)
    };

    private ArcadeSnakeRun Published(Guid subject, int score, long duration, bool won)
    {
        var run = Pending(subject);
        run.PublishedProfileSub = subject; run.CompletedAtUtc = clock.Now;
        run.Score = score; run.DurationMs = duration; run.Won = won; run.ReplayHash = new string('A', 64);
        return run;
    }

    private ArcadeSnakeController Controller(AppDbContext db, Guid subject)
    {
        var controller = new ArcadeSnakeController(db, clock)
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
    private static GoldenPackage Fixtures()
    {
        var assembly = typeof(ArcadeSnakeTests).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames()
            .Single(name => name.EndsWith(".arcade-snake-replays.json", StringComparison.Ordinal)))!;
        return JsonSerializer.Deserialize<GoldenPackage>(stream, Json)!;
    }
    private sealed record GoldenPackage(string RulesVersion, GoldenCase[] Cases);
    private sealed record GoldenCase(string Name, uint Seed, ArcadeSnakeFinish Replay, GoldenExpected Expected);
    private sealed record GoldenExpected(int Score, long DurationMs, bool Won);
    private sealed class Clock(DateTimeOffset instant) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = instant;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
