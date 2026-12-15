using System.Security.Claims;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Tests;

public sealed class CtfEventsTests : IAsyncLifetime
{
    private sealed class Clock : TimeProvider
    {
        public DateTime Now { get; set; } = new(2026, 12, 15, 8, 0, 0, DateTimeKind.Utc);
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private readonly Clock clock = new();
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private AppDbContext db = null!;
    private readonly Guid host = Guid.NewGuid(), sara = Guid.NewGuid(), jonas = Guid.NewGuid(), visitor = Guid.NewGuid();
    private readonly Guid challenge = Guid.NewGuid(), version = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        await connection.OpenAsync();
        db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        db.CtfVersions.Add(new()
        {
            Id = version, Challenge = new() { Id = challenge, AuthorSub = visitor }, Number = 1,
            AuthorSub = visitor, Approved = true, State = "approved", Title = "Stjernestøv",
            StartPoints = 500, MinPoints = 100, Drop = 25, FlagCount = 3, FlagsJson = "Hemmelig"
        });
        db.CtfProfiles.AddRange(
            new() { UserSub = sara, Alias = "Nordlys", AliasKey = "NORDLYS", RealName = "Sara", Hidden = true },
            new() { UserSub = jonas, Alias = "Orbit", AliasKey = "ORBIT", RealName = "Jonas" },
            new() { UserSub = visitor, Alias = "Sydlys", AliasKey = "SYDLYS", RealName = "Anders" });
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await db.DisposeAsync();
        await connection.DisposeAsync();
    }

    private CtfEventsController As(Guid user, bool teacher = false)
    {
        db.ChangeTracker.Clear();
        var identity = new ClaimsIdentity([new Claim("sub", user.ToString())], "test");
        if (teacher) identity.AddClaim(new Claim(ClaimTypes.Role, "Underviser"));
        return new(db, new(db), clock)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) } }
        };
    }

    private static T Value<T>(IActionResult response) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(response).Value);
    private CtfEventSave Request(string formation = "self") => new("Vinter", "Første runde", clock.Now.AddHours(1),
        clock.Now.AddHours(2), true, formation, 1, 2, [version]);
    private async Task<Guid> Game(string formation = "self") =>
        Value<Guid>(await As(host, true).Create(Request(formation), default));

    [Fact]
    public async Task OnlyOrganizerEditsApprovedSelectionBeforeStart()
    {
        var request = Request();
        Assert.IsType<ForbidResult>(await As(sara).Create(request, default));
        Assert.IsType<ForbidResult>(await As(sara).Catalog(default));
        Assert.IsType<BadRequestObjectResult>(await As(host, true).Create(request with { VersionIds = [Guid.NewGuid()] }, default));
        var game = await Game();
        var updated = request with { Title = "Anden runde", Version = 1 };
        Assert.IsType<NotFoundResult>(await As(jonas, true).Update(game, updated, default));
        Assert.Equal(game, Value<Guid>(await As(host, true).Update(game, updated, default)));
        Assert.IsType<ConflictObjectResult>(await As(host, true).Update(game, updated, default));
        var summary = Assert.Single(Value<CtfEventIndex>(await As(sara).List(default)).Events);
        Assert.Equal(updated.Title, summary.Title);
        Assert.False(summary.Registered);
        Assert.Empty(Value<CtfEventDetail>(await As(sara).Detail(game, default)).Challenges);
        clock.Now = request.StartsAtUtc;
        Assert.IsType<ConflictObjectResult>(await As(host, true).Update(game, updated with { Version = 2 }, default));
    }

    [Fact]
    public async Task MembershipUsesAliasesAndRecordsBothSidesOfATransfer()
    {
        var game = await Game();
        var north = Value<Guid>(await As(sara).CreateTeam(game, new("Nord"), default));
        var south = Value<Guid>(await As(host, true).CreateTeam(game, new("Syd"), default));
        Assert.IsType<NoContentResult>(await As(jonas).Assign(game, new(north), default));
        Assert.IsType<ConflictObjectResult>(await As(visitor).Assign(game, new(north), default));
        Assert.IsType<ConflictObjectResult>(await As(visitor).CreateTeam(game, new("NORD"), default));
        var spectator = Value<CtfEventDetail>(await As(visitor).Detail(game, default));
        Assert.Empty(spectator.Participants);
        Assert.Contains("Nordlys", spectator.Teams.Single(t => t.Id == north).Aliases);
        Assert.DoesNotContain("Sara", System.Text.Json.JsonSerializer.Serialize(spectator));
        var owner = Value<CtfEventDetail>(await As(host, true).Detail(game, default));
        var member = owner.Participants.Single(m => m.RealName == "Sara");
        Assert.IsType<ForbidResult>(await As(jonas).Assign(game, new(south, member.MembershipId), default));
        clock.Now = clock.Now.AddMinutes(70);
        Assert.IsType<ForbidResult>(await As(sara).Assign(game, new(south), default));
        Assert.IsType<ConflictObjectResult>(await As(sara).Leave(game, default));
        Assert.IsType<NoContentResult>(await As(host, true).Assign(game, new(south, member.MembershipId), default));
        var periods = await db.CtfEventMembers.Where(m => m.UserSub == sara).OrderBy(m => m.JoinedAtUtc).ToArrayAsync();
        Assert.Equal(2, periods.Length);
        Assert.Equal(north, periods[0].TeamId);
        Assert.Equal(host, periods[0].LeftBySub);
        Assert.Equal(clock.Now, periods[0].LeftAtUtc);
        Assert.Equal(south, periods[1].TeamId);
        Assert.Equal(periods[0].LeftAtUtc, periods[1].JoinedAtUtc);
        Assert.Null(periods[1].LeftAtUtc);
        Assert.Equal("Syd", Value<CtfEventDetail>(await As(sara).Detail(game, default)).Event.MyTeamName);
        Assert.Equal("Nord", Value<CtfEventDetail>(await As(jonas).Detail(game, default)).Event.MyTeamName);
    }

    [Fact]
    public async Task ImportedGroupIsASnapshotOfLinkedMembersWithinTheTeachersOwnHold()
    {
        var game = await Game("groups");
        var hold = new Hold { Id = Guid.NewGuid(), Name = "H1", Forloeb = new() { Id = Guid.NewGuid(), Name = "H1", CreatedBySub = host } };
        var g = new LearningGroup { Id = Guid.NewGuid(), Name = "Makkerpar", HoldId = hold.Id };
        var linked = new Membership { Id = Guid.NewGuid(), Hold = hold, UserSub = sara, DisplayName = "Sara" };
        var shadow = new Membership { Id = Guid.NewGuid(), Hold = hold, LectioId = "shadow", DisplayName = "Elev" };
        g.Members.Add(new() { Membership = linked });
        g.Members.Add(new() { Membership = shadow });
        db.LearningGroups.Add(g);
        await db.SaveChangesAsync();
        Assert.IsType<NotFoundResult>(await As(sara).Groups(game, default));
        Assert.IsType<ForbidResult>(await As(sara).CreateTeam(game, new("Privat"), default));
        var source = Assert.Single(Value<CtfEventGroup[]>(await As(host, true).Groups(game, default)));
        Assert.False(source.Members.Single(m => m.MembershipId == shadow.Id).Linked);
        Assert.IsType<ConflictObjectResult>(await As(host, true).CreateTeam(game, new("A", g.Id, [shadow.Id]), default));
        Assert.IsType<ConflictObjectResult>(await As(host, true).CreateTeam(game, new("A", g.Id, [Guid.NewGuid()]), default));
        Assert.IsType<NoContentResult>(await As(sara).Join(game, default));
        var team = Value<Guid>(await As(host, true).CreateTeam(game, new("A", g.Id, [linked.Id]), default));
        Assert.Equal(team, Value<CtfEventDetail>(await As(sara).Detail(game, default)).Event.MyTeamId);
        Assert.Equal("Makkerpar", (await db.LearningGroups.SingleAsync()).Name);
        Assert.Equal(2, await db.LearningGroupMembers.CountAsync());
        Assert.IsType<ConflictObjectResult>(await As(host, true).CreateTeam(game, new("B", g.Id, [linked.Id]), default));
    }

    [Fact]
    public async Task TeacherCanAssignByAliasButSelfSelectionRequiresPermissionAndTheSameEvent()
    {
        var teacherGame = await Game("teacher");
        var team = Value<Guid>(await As(host, true).CreateTeam(teacherGame, new("Nord"), default));
        Assert.IsType<ForbidResult>(await As(sara).Assign(teacherGame, new(team), default));
        Assert.IsType<NoContentResult>(await As(host, true).Assign(teacherGame, new(team, Alias: "nordlys"), default));
        Assert.Equal(team, Value<CtfEventDetail>(await As(sara).Detail(teacherGame, default)).Event.MyTeamId);
        var other = await Game();
        Assert.IsType<NotFoundResult>(await As(sara).Assign(other, new(team), default));
        Assert.IsType<ConflictObjectResult>(await As(Guid.NewGuid()).Join(other, default));
    }

    [Fact]
    public async Task SoloAndCompleteTeamsAreReadyButWaitingPlayersAndIncompleteTeamsAreNot()
    {
        var solo = Value<Guid>(await As(host, true).Create(Request() with { TeamMode = false }, default));
        var game = Value<Guid>(await As(host, true).Create(Request() with { MinTeamSize = 2 }, default));
        Assert.IsType<NoContentResult>(await As(sara).Join(solo, default));
        Assert.IsType<NoContentResult>(await As(sara).Join(solo, default));
        Assert.IsType<NoContentResult>(await As(sara).Join(game, default));
        var rows = Value<CtfEventIndex>(await As(sara).List(default)).Events;
        Assert.True(rows.Single(e => e.Id == solo).Ready);
        Assert.Equal(1, rows.Single(e => e.Id == solo).MemberCount);
        Assert.False(rows.Single(e => e.Id == game).Ready);
        var team = Value<Guid>(await As(sara).CreateTeam(game, new("Makkerpar"), default));
        Assert.False(Value<CtfEventDetail>(await As(sara).Detail(game, default)).Event.Ready);
        Assert.IsType<NoContentResult>(await As(jonas).Assign(game, new(team), default));
        Assert.True(Value<CtfEventDetail>(await As(sara).Detail(game, default)).Event.Ready);
        Assert.IsType<NoContentResult>(await As(jonas).Leave(game, default));
        Assert.False(Value<CtfEventDetail>(await As(sara).Detail(game, default)).Event.Ready);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TeamThatReachedTheMinimumDuringTheCompetitionCanContinueAfterTransfer(bool completedAfterStart)
    {
        var game = Value<Guid>(await As(host, true).Create(Request() with { MinTeamSize = 2 }, default));
        var north = Value<Guid>(await As(sara).CreateTeam(game, new("Nord"), default));
        var south = Value<Guid>(await As(host, true).CreateTeam(game, new("Syd"), default));
        if (completedAfterStart) clock.Now = clock.Now.AddMinutes(70);
        Assert.IsType<NoContentResult>(await As(host, true).Assign(game, new(north, Alias: "Orbit"), default));
        clock.Now = clock.Now.AddMinutes(completedAfterStart ? 1 : 70);
        var owner = Value<CtfEventDetail>(await As(host, true).Detail(game, default));
        var member = owner.Participants.Single(p => p.Alias == "Orbit");
        Assert.IsType<NoContentResult>(await As(host, true).Assign(game, new(south, member.MembershipId), default));
        var result = Value<CtfEventDetail>(await As(sara).Detail(game, default));
        Assert.True(result.Event.Ready);
        Assert.True(result.Teams.Single(t => t.Id == north).Ready);
        Assert.False(result.Teams.Single(t => t.Id == south).Ready);
        Assert.False(Value<CtfEventDetail>(await As(jonas).Detail(game, default)).Event.Ready);
    }

    [Theory]
    [InlineData(0, 500)]
    [InlineData(12, 200)]
    [InlineData(1000, 100)]
    public async Task TrainingGetsFreshActivityAndFrozenPointsOnlyAfterTheLastEvent(int awards, int expected)
    {
        var game = await Game();
        var original = await db.CtfActivities.SingleAsync();
        original.AwardCount = awards;
        await db.SaveChangesAsync();
        CtfEventRelease request = new([original.Id]);
        Assert.IsType<ConflictObjectResult>(await As(host, true).Release(game, request, default));
        Assert.IsType<ForbidResult>(await As(sara).Release(game, request, default));
        clock.Now = clock.Now.AddHours(1);
        await Game();
        clock.Now = clock.Now.AddHours(1);
        Assert.IsType<ConflictObjectResult>(await As(host, true).Release(game, request, default));
        Assert.IsType<ConflictObjectResult>(await As(sara).Join(game, default));
        clock.Now = clock.Now.AddHours(1);
        Assert.IsType<NoContentResult>(await As(host, true).Release(game, request, default));
        Assert.IsType<ConflictObjectResult>(await As(host, true).Release(game, request, default));
        Assert.IsType<ConflictObjectResult>(await As(host, true).Create(Request(), default));
        var training = await db.CtfActivities.SingleAsync(a => a.EventId == null);
        Assert.Equal(0, training.AwardCount);
        Assert.Equal(original.Id, training.SourceActivityId);
        Assert.Equal(expected, training.FrozenPoints);
        Assert.Empty(Value<CtfEventChallenge[]>(await As(host, true).Catalog(default)));
        Assert.Equal(awards, (await db.CtfActivities.SingleAsync(a => a.Id == original.Id)).AwardCount);
    }
}
