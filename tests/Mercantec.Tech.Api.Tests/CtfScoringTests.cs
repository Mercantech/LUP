using System.Security.Claims;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Ctf;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Mercantec.Tech.Api.Tests;

public sealed class CtfScoringTests : IAsyncLifetime
{
    private readonly SqliteConnection local = new("Data Source=:memory:");
    private readonly Guid sara = Guid.NewGuid(), jonas = Guid.NewGuid(), author = Guid.NewGuid(), teacher = Guid.NewGuid();
    private readonly Guid north = Guid.NewGuid(), south = Guid.NewGuid(), game = Guid.NewGuid(), taskId = Guid.NewGuid();
    private readonly Guid version = Guid.NewGuid(), key = Guid.NewGuid();
    private AppDbContext db = null!;
    private static readonly DateTime Now = DateTime.UtcNow;

    public async Task InitializeAsync()
    {
        await local.OpenAsync();
        db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(local).Options);
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync() { await db.DisposeAsync(); await local.DisposeAsync(); }

    private async Task Seed(AppDbContext data, bool teams)
    {
        data.CtfProfiles.AddRange(new CtfProfile { UserSub = sara, Alias = "Alpha", AliasKey = "ALPHA", RealName = "Sara" },
            new CtfProfile { UserSub = jonas, Alias = "Beta", AliasKey = "BETA", RealName = "Jonas", Hidden = true },
            new CtfProfile { UserSub = teacher, Alias = "Gamma", AliasKey = "GAMMA", RealName = "Underviser" },
            new CtfProfile { UserSub = author, Alias = "Delta", AliasKey = "DELTA", RealName = "Forfatter" });
        data.CtfEvents.Add(new() { Id = game, Title = "Konfiguration", OwnerSub = teacher, TeamMode = teams,
            StartsAtUtc = Now.AddMinutes(-5), EndsAtUtc = Now.AddMinutes(25), MinTeamSize = 2 });
        if (teams)
        {
            data.CtfTeams.AddRange(new CtfTeam { Id = north, EventId = game, Name = "Nord", NameKey = "NORD" },
                new CtfTeam { Id = south, EventId = game, Name = "Syd", NameKey = "SYD" });
        }
        foreach (var id in new[] { sara, jonas, teacher, author })
            data.CtfEventMembers.Add(new() { Id = Guid.NewGuid(), EventId = game, UserSub = id,
                TeamId = teams ? id == sara || id == jonas ? north : south : null, JoinedAtUtc = Now.AddMinutes(-10) });
        data.CtfVersions.Add(new() { Id = version, Challenge = new() { Id = key, AuthorSub = author, CurrentNumber = 1 },
            AuthorSub = author, Number = 1, Approved = true, State = "approved", Title = "To svar", Category = "Logik",
            StartPoints = 500, MinPoints = 100, Drop = 25, FlagCount = 2, FlagsJson = "[\"first-secret\",\"last-secret\"]" });
        data.CtfActivities.Add(new() { Id = taskId, ChallengeId = key, VersionId = version, EventId = game });
        data.CtfExclusions.Add(new() { UserSub = teacher, ChallengeId = key });
        await data.SaveChangesAsync();
        data.ChangeTracker.Clear();
    }

    private CtfController Player(Guid sub) => new(db, new CourseAccess(db), new ConfigurationBuilder().Build(),
        new EphemeralDataProtectionProvider())
    {
        ControllerContext = new() { HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", sub.ToString()),
                new Claim("role", sub == teacher ? "Teacher" : "Student")], "test"))
        }}
    };

    private static T Ok<T>(IActionResult action) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(action).Value);
    private async Task<CtfReceipt> Send(Guid user, string flag, Guid? id = null) =>
        Ok<CtfReceipt>(await Player(user).Answer(id ?? taskId, new(flag), default));

    [Fact]
    public async Task AdmissionUsesReceiptTimeEvenWhenProcessingIsDelayed()
    {
        await Seed(db, false);
        var contest = await db.CtfEvents.SingleAsync();
        contest.EndsAtUtc = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
        Assert.Null(await CtfAccess.OpenAsync(db, sara, taskId, default));
        Assert.Null(await CtfAccess.OpenAsync(db, sara, taskId, default, contest.StartsAtUtc.AddTicks(-1)));
        Assert.NotNull(await CtfAccess.OpenAsync(db, sara, taskId, default, contest.StartsAtUtc));
        Assert.NotNull(await CtfAccess.OpenAsync(db, sara, taskId, default, contest.EndsAtUtc.AddTicks(-1)));
        Assert.Null(await CtfAccess.OpenAsync(db, sara, taskId, default, contest.EndsAtUtc));
    }

    [Fact]
    public async Task TwoFlagsOneAwardAndTrainingPreservesFirstIndividualAward()
    {
        await Seed(db, false);
        var view = Ok<CtfTaskDetail>(await Player(sara).Detail(taskId, default));
        Assert.DoesNotContain("secret", JsonSerializer.Serialize(view));
        Assert.False((await Send(sara, "wrong")).Correct);
        Assert.Equal(1, (await Send(sara, "first-secret")).Task.Found);
        Assert.Equal(1, (await Send(sara, "first-secret")).Task.Found);
        var done = (await Send(sara, "last-secret")).Task;
        Assert.Equal((500, 475, 1), (done.Earned, done.Points, done.Awards));
        Assert.Equal(1, (await Send(sara, "last-secret")).Task.Awards);
        var bank = await Release();
        await Send(sara, "first-secret", bank);
        Assert.Equal(0, (await Send(sara, "last-secret", bank)).Task.Earned);
        Assert.Equal(500, Ok<CtfMe>(await Player(sara).Me(default)).Points);
        Assert.Single(Ok<CtfTaskList>(await Player(sara).List(null, default)).Tasks);
        Assert.IsType<NotFoundObjectResult>(await Player(sara).Detail(taskId, default));
    }

    private async Task<Guid> Release()
    {
        var g = await db.CtfEvents.SingleAsync();
        g.EndsAtUtc = Now.AddSeconds(-1);
        await db.SaveChangesAsync();
        var api = new CtfEventsController(db, new CourseAccess(db), TimeProvider.System)
            { ControllerContext = Player(teacher).ControllerContext };
        Assert.IsType<NoContentResult>(await api.Release(game, new([taskId]), default));
        return await db.CtfActivities.Where(a => a.EventId == null).Select(a => a.Id).SingleAsync();
    }

    [Fact]
    public async Task TeamProgressPrivacyAndIndependentTraining()
    {
        await Seed(db, true);
        await Send(sara, "first-secret");
        var result = await Send(jonas, "last-secret");
        Assert.Equal(500, result.Task.Earned);
        var board = Ok<CtfBoard>(await Player(author).EventStandings(game, default));
        Assert.Equal(["Alpha", "Beta"], board.Rows[0].Members);
        Assert.DoesNotContain("Jonas", JsonSerializer.Serialize(board));
        Assert.IsType<ForbidResult>(await Player(sara).Identities("Beta", default));
        Assert.Equal("Jonas", Assert.Single(Ok<CtfIdentity[]>(await Player(teacher).Identities("Beta", default))).RealName);
        var bank = await Release();
        var profile = Ok<CtfMe>(await Player(jonas).Me(default));
        Assert.Equal(0, profile.Points);
        Assert.Equal(500, Assert.Single(profile.Results).Points);
        await Send(jonas, "first-secret", bank);
        Assert.Equal(475, (await Send(jonas, "last-secret", bank)).Task.Earned);
        Assert.Empty((await CtfStandings.PersonalAsync(db, sara, null, "all", default)).Rows);
        Assert.Equal(475, Ok<CtfMe>(await Player(jonas).Me(default)).Points);
    }

    [Fact]
    public async Task FormerMembersLoseAccessButTheirAnswerAccessStillBlocksBothTeams()
    {
        await Seed(db, true);
        var old = await db.CtfEventMembers.SingleAsync(m => m.UserSub == author);
        old.LeftAtUtc = DateTime.UtcNow;
        db.CtfEventMembers.Add(new() { EventId = game, TeamId = north, UserSub = author, JoinedAtUtc = DateTime.UtcNow });
        db.CtfExclusions.RemoveRange(db.CtfExclusions);
        await db.SaveChangesAsync();
        Assert.False(await CtfAccess.CanReadVersionAsync(db, author, version, default, south));
        Assert.True(await CtfAccess.CanReadVersionAsync(db, teacher, version, default, south));
        foreach (var u in new[] { sara, teacher })
        {
            await Send(u, "first-secret");
            var done = (await Send(u, "last-secret")).Task;
            Assert.True(done.Complete);
            Assert.Equal((0, 0, 500), (done.Earned, done.Awards, done.Points));
        }
    }

    [Fact]
    public async Task ReviewersCannotChangePriceAndOptOutAppliesToAllPeriods()
    {
        await Seed(db, false);
        foreach (var u in new[] { author, teacher, jonas, sara })
        {
            await Send(u, "last-secret");
            await Send(u, "first-secret");
        }
        foreach (var period in new[] { "all", "week", "month", "year" })
            Assert.Equal("Alpha", Assert.Single((await CtfStandings.PersonalAsync(db, sara, null, period, default)).Rows).Name);
        var board = (await CtfStandings.EventAsync(db, sara, game, default))!;
        Assert.Equal("Beta", board.Rows.First().Name);
        Assert.Equal(475, board.Rows[1].Points);
        Assert.Equal(2, (await db.CtfActivities.SingleAsync()).AwardCount);
        Assert.IsType<ForbidResult>(await Player(sara).Standings(Guid.NewGuid(), "week", default));
        Assert.IsType<ConflictObjectResult>(await Player(sara).UpdateMe(new("bEtA", false), default));
    }

    [Fact]
    public void DanishCalendarAndMinimumAreIndependentOfHostTimeZone()
    {
        Assert.Equal(new DateTime(2026, 3, 29, 22, 0, 0, DateTimeKind.Utc),
            CtfStandings.Since("week", new DateTime(2026, 3, 29, 23, 10, 0, DateTimeKind.Utc)));
        var v = new CtfVersion { StartPoints = 500, MinPoints = 100, Drop = 25 };
        Assert.Equal(200, CtfScoring.Value(new() { AwardCount = 12 }, v));
        Assert.Equal(100, CtfScoring.Value(new() { AwardCount = int.MaxValue }, v));
        Assert.Equal(225, CtfScoring.Value(new() { FrozenPoints = 225, AwardCount = 45 }, v));
    }

    [Fact]
    public void PostgresSnapshotMatchesModel()
    {
        using var pg = new AppDbContextFactory().CreateDbContext([]);
        Assert.False(pg.Database.HasPendingModelChanges());
    }

    [LocalPostgres]
    public async Task ConcurrentPostgresSubmissionsAreSerialized()
    {
        // Opt-in with a local test instance. Only create and remove a newly named database.
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("CTF_TEST_POSTGRES"))
            { Database = "lup_ctf_test_" + Guid.NewGuid().ToString("N"), Pooling = false };
        Assert.Contains(settings.Host, new[] { "127.0.0.1", "localhost", "::1" });
        AppDbContext Open() => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(settings.ConnectionString).Options);
        await using var pg = Open();
        await pg.Database.MigrateAsync();
        try
        {
            await Seed(pg, true);
            async Task Answer(Guid sub, string value)
            {
                await using var session = Open();
                var result = await CtfScoring.SubmitAsync(session, sub, taskId, value, default);
                Assert.True(result?.Correct);
            }
            await Answer(sara, "first-secret");
            await Task.WhenAll(Enumerable.Range(0, 10).Select(i => Answer(i % 2 == 0 ? sara : jonas, "last-secret")));
            var teamScore = await pg.CtfProgress.AsNoTracking().SingleAsync();
            Assert.Equal((500, false), (teamScore.Points, teamScore.Personal));
            Assert.Equal(1, (await pg.CtfActivities.AsNoTracking().SingleAsync()).AwardCount);
            var events = new CtfEventsController(pg, new CourseAccess(pg), TimeProvider.System)
                { ControllerContext = Player(sara).ControllerContext };
            Assert.True(Assert.Single(Ok<CtfEventIndex>(await events.List(default)).Events).Ready);
            Assert.Equal(500, (await CtfStandings.EventAsync(pg, sara, game, default))!.Rows[0].Points);
            var solo = Guid.NewGuid();
            var id = Guid.NewGuid();
            pg.CtfEvents.Add(new() { Id = solo, OwnerSub = teacher, StartsAtUtc = Now.AddMinutes(-1), EndsAtUtc = Now.AddMinutes(5) });
            pg.CtfActivities.Add(new() { Id = id, ChallengeId = key, VersionId = version, EventId = solo });
            foreach (var u in new[] { sara, jonas }) pg.CtfEventMembers.Add(new() { EventId = solo, UserSub = u, JoinedAtUtc = Now });
            await pg.SaveChangesAsync();
            async Task Solve(Guid sub)
            {
                await using var session = Open();
                await CtfScoring.SubmitAsync(session, sub, id, "first-secret", default);
                session.ChangeTracker.Clear();
                await CtfScoring.SubmitAsync(session, sub, id, "last-secret", default);
            }
            await Task.WhenAll(Solve(sara), Solve(jonas));
            Assert.Equal(new[] { 475, 500 }, await pg.CtfProgress.Where(x => x.Personal).OrderBy(x => x.Points).Select(x => x.Points).ToArrayAsync());
            Assert.Single((await CtfStandings.PersonalAsync(pg, sara, null, "all", default)).Rows);
        }
        finally { await pg.Database.EnsureDeletedAsync(); }
    }

    private sealed class LocalPostgresAttribute : FactAttribute
    {
        public LocalPostgresAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CTF_TEST_POSTGRES")))
                Skip = "Set CTF_TEST_POSTGRES to run the isolated PostgreSQL concurrency test.";
        }
    }
}
