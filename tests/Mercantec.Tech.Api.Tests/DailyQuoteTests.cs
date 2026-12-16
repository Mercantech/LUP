using System.Security.Claims;
using System.Text.Json;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Data.Migrations;
using Mercantec.Tech.Api.Olc;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;

namespace Mercantec.Tech.Api.Tests;

public sealed class DailyQuoteTests : IAsyncLifetime
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly Clock clock = new();
    private readonly Guid student = Guid.NewGuid(), teacher = Guid.NewGuid();
    private readonly DateOnly today = new(2026, 12, 16);
    private readonly AppDbContext db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlite("Data Source=:memory:").Options);

    public async Task InitializeAsync()
    {
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync() => db.DisposeAsync().AsTask();

    private DailyQuotesController Actor(Guid? sub, string role = "Elev", string name = "Testperson")
    {
        var identity = new ClaimsIdentity([new Claim("role", role), new Claim("name", name)], "test");
        if (sub.HasValue) identity.AddClaim(new Claim("sub", sub.ToString()!));
        return new DailyQuotesController(db, clock)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) } }
        };
    }

    private DailyQuotesController Teacher => Actor(teacher, "Underviser");
    private static DailyQuoteBoard Board(IActionResult result) =>
        Assert.IsType<DailyQuoteBoard>(Assert.IsType<OkObjectResult>(result).Value);

    private async Task<Guid> Propose(string text)
    {
        var board = Board(await Actor(student).Submit(new(text, null), default));
        return Assert.Single(board.Entries, x => x.Text == text).Id;
    }

    [Fact]
    public void MigrationAddsOnlyQuoteTableAndEnforcesOneSelectionPerDay()
    {
        var migration = new DailyQuotes();
        var table = Assert.Single(migration.UpOperations.OfType<CreateTableOperation>());
        Assert.Equal("daily_quotes", table.Name);
        var index = Assert.Single(migration.UpOperations.OfType<CreateIndexOperation>(), i => i.IsUnique);
        Assert.Equal("Day", Assert.Single(index.Columns));
        Assert.Equal(table.Name, Assert.IsType<DropTableOperation>(Assert.Single(migration.DownOperations)).Name);
    }

    [Fact]
    public async Task BoardRequiresSubAndLimitsModerationToTeachers()
    {
        Assert.True(Attribute.IsDefined(typeof(DailyQuotesController), typeof(AuthorizeAttribute)));
        var id = await Propose("Forslag");
        foreach (var actor in new[] { Actor(null, "Teacher"), Actor(Guid.Empty, "Admin") })
        {
            Assert.IsType<ForbidResult>(await actor.Get(default));
            Assert.IsType<ForbidResult>(await actor.Submit(new("Tekst", null), default));
            Assert.IsType<ForbidResult>(await actor.Remove(id, default));
            Assert.IsType<ForbidResult>(await actor.Select(id, new(today, null), default));
            Assert.IsType<ForbidResult>(await actor.Unselect(id, default));
        }
        Assert.IsType<ForbidResult>(await Actor(student).Select(id, new(today, null), default));
        Assert.IsType<ForbidResult>(await Actor(student).Unselect(id, default));
        Assert.IsType<NotFoundObjectResult>(await Actor(Guid.NewGuid()).Remove(id, default));
        Assert.Null(Board(await Teacher.Get(default)).Current);
    }

    [Fact]
    public async Task StudentsSeeOnlyTheirOwnEntriesAndThePublicSelection()
    {
        var peer = Actor(Guid.NewGuid());
        var own = Board(await Actor(student, name: "  Emil  ").Submit(new(" Test   først. ", "  En bog "), default));
        Assert.False(own.CanChoose);
        Assert.Null(own.Current);
        var mine = Assert.Single(own.Entries);
        Assert.True(mine.Mine);
        Assert.Equal(clock.Now, mine.CreatedAt);
        Assert.Null(mine.SubmittedBy);
        Assert.Equal("Test først.", mine.Text);
        Assert.Equal("En bog", mine.Source);
        Assert.Empty(Board(await peer.Get(default)).Entries);
        var queue = Board(await Teacher.Get(default));
        Assert.True(queue.CanChoose);
        Assert.Equal("Emil", Assert.Single(queue.Entries).SubmittedBy);
        Assert.False(queue.Entries[0].Mine);

        Board(await Teacher.Select(mine.Id, new(today, null), default));
        var visible = Board(await peer.Get(default));
        Assert.Empty(visible.Entries);
        Assert.Equal(new DailyQuoteToday(today, mine.Text, mine.Source), visible.Current);
        Assert.DoesNotContain("Emil", JsonSerializer.Serialize(visible));
        Assert.DoesNotContain(mine.Id.ToString(), JsonSerializer.Serialize(visible));
        Assert.IsType<ConflictObjectResult>(await Actor(student).Remove(mine.Id, default));
        Assert.IsType<ConflictObjectResult>(await Teacher.Remove(mine.Id, default));
    }

    [Fact]
    public async Task InvalidInputAndDuplicatePendingSuggestionsAreRejectedWithoutLeakingAnotherStudentsText()
    {
        var actor = Actor(student);
        foreach (var value in new[] { "", "   ", "<script>", "a\nb", "a\u202eb", new string('a', 141) })
            Assert.IsType<BadRequestObjectResult>(await actor.Submit(new(value, null), default));
        foreach (var value in new[] { "a\tb", "<navn>", new string('a', 41) })
            Assert.IsType<BadRequestObjectResult>(await actor.Submit(new("Ok", value), default));
        var id = await Propose("Prøv igen");
        Assert.IsType<ConflictObjectResult>(await actor.Submit(new(" PRØV   igen ", "En bog"), default));
        var peer = Actor(Guid.NewGuid());
        Assert.Single(Board(await peer.Submit(new("Prøv igen", null), default)).Entries);
        for (var i = 1; i < DailyQuoteInput.MaxPending; ++i) await Propose($"Prøv {i}");
        Assert.IsType<ConflictObjectResult>(await actor.Submit(new("En til", null), default));
        var afterRemoval = Board(await actor.Remove(id, default));
        Assert.DoesNotContain(afterRemoval.Entries, q => q.Id == id);
        var atLimit = Board(await actor.Submit(new(new string('t', 140), new string('k', 40)), default));
        Assert.Equal(DailyQuoteInput.MaxPending, atLimit.Entries.Length);
    }

    [Fact]
    public async Task DismissedAndWithdrawnEntriesCannotBeSelected()
    {
        var id = await Propose("Forslag");
        var withdrawn = await Propose("Træk tilbage");
        var dismissed = Board(await Teacher.Remove(id, default));
        Assert.Null(dismissed.Current);
        Assert.True(Assert.Single(dismissed.Entries, e => e.Id == id).Dismissed);
        var after = Board(await Actor(student).Remove(withdrawn, default));
        Assert.True(Assert.Single(after.Entries).Dismissed);
        Assert.IsType<ConflictObjectResult>(await Teacher.Select(id, new(today, null), default));
        Assert.IsType<NotFoundObjectResult>(await Teacher.Select(withdrawn, new(today, null), default));
    }

    [Fact]
    public async Task TeachersCanReplaceOnlyTheExpectedProposalAndReleaseTheOldOne()
    {
        var a = await Propose("Første");
        var b = await Propose("Andet");
        var other = Actor(Guid.NewGuid(), "Instructor");
        Board(await Teacher.Select(a, new(today, null), default));
        Assert.IsType<ConflictObjectResult>(await other.Select(b, new(today, null), default));
        Assert.IsType<ConflictObjectResult>(await other.Select(b, new(today, Guid.NewGuid()), default));
        Assert.IsType<ConflictObjectResult>(await other.Select(a, new(today.AddDays(1), null), default));
        var replaced = Board(await other.Select(b, new(today, a), default));
        Assert.Equal("Andet", replaced.Current!.Text);
        Assert.Null(Assert.Single(replaced.Entries, e => e.Id == a).Day);
        Assert.IsType<ConflictObjectResult>(await Teacher.Unselect(a, default));
        Assert.Null(Board(await other.Unselect(b, default)).Current);
        Assert.IsType<ConflictObjectResult>(await Teacher.Select(a, new(today, b), default));
        Assert.Null(Board(await Teacher.Get(default)).Current);
    }

    [Theory]
    [InlineData(12, 22)]
    [InlineData(6, 21)]
    public async Task CalendarFollowsCopenhagenMidnightAndDoesNotAllowPastEdits(int month, int hour)
    {
        clock.Now = new DateTimeOffset(2026, month, 16, hour, 59, 59, TimeSpan.Zero);
        var local = new DateOnly(2026, month, 16);
        var a = await Propose("I dag");
        var b = await Propose("I morgen");
        Assert.IsType<BadRequestObjectResult>(await Teacher.Select(a, new(local.AddDays(-1), null), default));
        Assert.IsType<BadRequestObjectResult>(await Teacher.Select(a, new(local.AddDays(91), null), default));
        Board(await Teacher.Select(a, new(local, null), default));
        var chosen = Board(await Teacher.Select(b, new(local.AddDays(1), null), default));
        Assert.Equal("I dag", chosen.Current!.Text);
        clock.Now = clock.Now.AddSeconds(1);
        Assert.Equal("I morgen", Board(await Actor(Guid.NewGuid()).Get(default)).Current!.Text);
        Assert.IsType<ConflictObjectResult>(await Teacher.Unselect(a, default));
        Assert.IsType<ConflictObjectResult>(await Teacher.Remove(a, default));
        clock.Now = clock.Now.AddDays(1);
        Assert.Null(Board(await Teacher.Get(default)).Current);
    }

    [Fact]
    public async Task ScreenShowsOnlyTodaysSelectionWhenEnabledWithoutARevisionChange()
    {
        var controller = new OlcDashboardController(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Olc:DashboardCode"] = "example" }).Build(), new EphemeralDataProtectionProvider())
            { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };
        var store = new OlcDisplayStore(db, clock);
        async Task<OlcDisplaySettings> Read() => Assert.IsType<OlcDisplaySettings>(
            Assert.IsType<JsonResult>(await controller.Settings(store, default)).Value);

        Assert.IsType<StatusCodeResult>(await controller.Settings(store, default));
        controller.Unlock("example");
        controller.Request.Headers.Cookie = controller.Response.Headers.SetCookie.ToString().Split(';')[0];
        var id = await Propose("Valgt");
        var future = await Propose("I morgen");
        await Propose("Ikke valgt");
        Board(await Teacher.Select(id, new(today, null), default));
        Board(await Teacher.Select(future, new(today.AddDays(1), null), default));
        Assert.Null((await Read()).Quote);

        var published = await store.TrySaveAsync(OlcDisplaySettings.Default with
        {
            Extras = new(ShowQuote: true), Quote = new(today, "Må ikke gemmes", null)
        }, default);
        Assert.Null(published!.Quote);
        var settings = await Read();
        Assert.Equal(new DailyQuoteToday(today, "Valgt", null), settings.Quote);
        var json = JsonSerializer.Serialize(settings);
        foreach (var hidden in new[] { "I morgen", "Ikke valgt", "Testperson", id.ToString() })
            Assert.DoesNotContain(hidden, json);

        Board(await Teacher.Unselect(id, default));
        var cleared = await Read();
        Assert.Equal(settings.Revision, cleared.Revision);
        Assert.Null(cleared.Quote);
        clock.Now = clock.Now.AddDays(1);
        Assert.Equal("I morgen", (await Read()).Quote!.Text);

        await db.Database.ExecuteSqlRawAsync("DROP TABLE daily_quotes");
        Assert.Equal(published with { QuoteUnavailable = true }, await Read());
    }
}
