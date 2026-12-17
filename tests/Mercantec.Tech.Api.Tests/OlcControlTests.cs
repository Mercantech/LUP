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

public sealed partial class OlcControlTests : IAsyncLifetime
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly Clock clock = new();
    private readonly EphemeralDataProtectionProvider protection = new();
    private readonly OlcHeartbeat ping = new("christmas", 4, 1920, 1080);
    private readonly AppDbContext db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlite("Data Source=:memory:").Options);

    public async Task InitializeAsync()
    {
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync() => db.DisposeAsync().AsTask();

    private OlcControlController Control(string role = "Underviser", bool hasSub = true)
    {
        var identity = new ClaimsIdentity([new Claim("role", role)], "test");
        if (hasSub) identity.AddClaim(new Claim("sub", Guid.NewGuid().ToString()));
        return new OlcControlController(new OlcDisplayStore(db, clock), clock)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) } }
        };
    }

    private OlcDashboardController Screen(string code = "example", string? cookie = null)
    {
        var screen = new OlcDashboardController(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Olc:DashboardCode"] = code }).Build(), protection)
            { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };
        if (cookie != null) screen.Request.Headers.Cookie = cookie;
        return screen;
    }

    private string Unlock()
    {
        var screen = Screen();
        screen.Unlock("example");
        return screen.Response.Headers.SetCookie.ToString().Split(';')[0];
    }

    [Fact]
    public async Task ADisplayTicketOnlyAllowsReadingAndChangingTheCodeRevokesIt()
    {
        var store = new OlcDisplayStore(db, clock);
        var screen = Screen("example");
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(await screen.Settings(store, default)).StatusCode);
        screen.Unlock("example");
        var cookie = screen.Response.Headers.SetCookie.ToString().Split(';')[0];
        screen.Request.Headers.Cookie = cookie;
        Assert.Equal(OlcDisplaySettings.Default, Assert.IsType<JsonResult>(await screen.Settings(store, default)).Value);
        var reset = Screen("changed");
        reset.Request.Headers.Cookie = cookie;
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(await reset.Settings(store, default)).StatusCode);

        Assert.True(Attribute.IsDefined(typeof(OlcControlController), typeof(AuthorizeAttribute)));
        foreach (var actor in new[] { Control("Student"), Control("Teacher", false) })
        {
            actor.Request.Headers.Cookie = cookie;
            Assert.IsType<ForbidResult>(await actor.Get(default));
            Assert.IsType<ForbidResult>(await actor.Put(OlcDisplaySettings.Default, default));
            Assert.IsType<ForbidResult>(await actor.Screens(new(db, clock), default));
            Assert.IsType<ForbidResult>(await actor.Rename(Guid.NewGuid(), new("Pi"), new(db, clock), default));
        }
    }

    [Fact]
    public async Task FirstTabsShareAnIdentityAndReauthorizationKeepsTheName()
    {
        var store = new OlcScreenStore(db, clock);
        var access = Unlock();
        var browser = Screen(cookie: access);
        var first = Assert.IsType<OlcScreen>(Assert.IsType<OkObjectResult>(await browser.Heartbeat(ping, store, default)).Value);
        Assert.True(first.Online);
        Assert.Equal(clock.Now, first.LastSeen);
        Assert.Matches("^Skærm [0-9A-F]{4}$", first.Name);
        var header = browser.Response.Headers.SetCookie.ToString();
        Assert.Contains("lup-olc-screen=", header);
        Assert.Contains("httponly", header.ToLowerInvariant());
        Assert.Contains("secure", header.ToLowerInvariant());
        Assert.DoesNotContain(first.Id.ToString(), header);
        var identity = header.Split(';')[0];
        var secondTab = Screen(cookie: access);
        Assert.Equal(first, Assert.IsType<OkObjectResult>(await secondTab.Heartbeat(ping, store, default)).Value);
        Assert.Single(await store.ListAsync(default));
        var rename = await Control("Admin").Rename(first.Id, new("  Tavlen  "), store, default);
        Assert.Equal(first with { Name = "Tavlen" }, Assert.IsType<OkObjectResult>(rename).Value);

        clock.Now = clock.Now.AddSeconds(15);
        var next = Screen(cookie: Unlock() + "; " + identity);
        var update = new OlcHeartbeat("dark", 8, 1280, 720);
        Assert.Equal(first with { Name = "Tavlen", LastSeen = clock.Now, Theme = "dark", Width = 1280, Height = 720, Revision = 8 },
            Assert.IsType<OkObjectResult>(await next.Heartbeat(update, store, default)).Value);
        Assert.False(next.Response.Headers.ContainsKey("Set-Cookie"));

        var stranger = Screen(cookie: Unlock() + "; lup-olc-screen=" + first.Id);
        var other = Assert.IsType<OlcScreen>(Assert.IsType<OkObjectResult>(await stranger.Heartbeat(ping, store, default)).Value);
        Assert.NotEqual(first.Id, other.Id);
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(await Screen(cookie: identity).Heartbeat(ping, store, default)).StatusCode);
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(await Screen("changed", access).Heartbeat(ping, store, default)).StatusCode);
    }

    [Fact]
    public async Task OnlineScreensComeFirstAndExpiredProfilesCannotBeReadOrRenamed()
    {
        var store = new OlcScreenStore(db, clock);
        var control = Control();
        var old = Guid.NewGuid();
        var recent = Guid.NewGuid();
        await store.RecordAsync(old, ping, default);
        clock.Now = clock.Now.AddSeconds(44);
        Assert.True(Assert.Single(await store.ListAsync(default)).Online);
        await store.RecordAsync(recent, ping, default);
        clock.Now = clock.Now.AddSeconds(1);
        var rows = Assert.IsType<OlcScreen[]>(Assert.IsType<OkObjectResult>(await control.Screens(store, default)).Value);
        Assert.Equal(new[] { recent, old }, rows.Select(r => r.Id));
        Assert.True(rows[0].Online);
        Assert.False(rows[1].Online);
        clock.Now = rows[1].LastSeen.AddDays(30);
        Assert.Equal(recent, Assert.Single(await store.ListAsync(default)).Id);
        Assert.IsType<NotFoundResult>(await control.Rename(old, new("OLC"), store, default));
        Assert.Equal(1, await store.DeleteExpiredAsync(default));
        Assert.Equal(1, await db.OlcScreens.CountAsync());
    }

    [Fact]
    public async Task ADisplayWithoutCookiesCanPollAndKeepsOneIdentityAcrossHeartbeats()
    {
        var session = Assert.IsType<OlcDashboardSession>(Assert.IsType<JsonResult>(
            Screen().Unlock("example", temporary: true)).Value);
        var screens = new OlcScreenStore(db, clock);
        var settings = new OlcDisplayStore(db, clock);
        async Task<OlcScreen> Poll()
        {
            var browser = Screen();
            browser.Request.Headers.Authorization = "Olc " + session.Ticket;
            Assert.IsType<JsonResult>(await browser.Settings(settings, default));
            Assert.IsType<JsonResult>(await browser.MessageEmojis(settings, default));
            return Assert.IsType<OlcScreen>(Assert.IsType<OkObjectResult>(
                await browser.Heartbeat(ping, screens, default)).Value);
        }

        var first = await Poll();
        Assert.Equal(first.Id, (await Poll()).Id);
    }

    [Fact]
    public async Task OnlyValidHeartbeatAndNameCanChangeTheRegistry()
    {
        var store = new OlcScreenStore(db, clock);
        var browser = Screen(cookie: Unlock());
        foreach (var invalid in new[]
        {
            ping with { Theme = "unknown" }, ping with { Revision = -1 },
            ping with { Width = 0 }, ping with { Height = 32769 }
        })
            Assert.IsType<BadRequestObjectResult>(await browser.Heartbeat(invalid, store, default));
        Assert.Empty(await store.ListAsync(default));
        Assert.False(browser.Response.Headers.ContainsKey("Set-Cookie"));
        var screen = await store.RecordAsync(Guid.NewGuid(), ping, default);
        foreach (var name in new[] { " ", "Skærm\nOLC", "<b>tekst</b>", new string('x', 49) })
            Assert.IsType<BadRequestObjectResult>(await Control().Rename(screen!.Id, new(name), store, default));
        Assert.Equal(screen, Assert.Single(await store.ListAsync(default)));
    }

    [Fact]
    public async Task AFullRegistryStillAcceptsKnownScreensAndReclaimsExpiredEntries()
    {
        var store = new OlcScreenStore(db, clock);
        var rows = Enumerable.Range(1, OlcScreenStore.MaximumScreens).Select(i => new OlcScreenState
        {
            Id = Guid.NewGuid(), Name = $"Pi {i}", Theme = "light", LastSeenUtc = clock.Now.UtcDateTime
        }).ToArray();
        db.OlcScreens.AddRange(rows);
        await db.SaveChangesAsync();
        Assert.Null(await store.RecordAsync(Guid.NewGuid(), ping, default));
        clock.Now = clock.Now.AddDays(1);
        Assert.NotNull(await store.RecordAsync(rows[0].Id, ping, default));
        clock.Now = clock.Now.AddDays(29);
        Assert.NotNull(await store.RecordAsync(Guid.NewGuid(), ping, default));
        Assert.Equal(2, await db.OlcScreens.CountAsync());
    }

    [Fact]
    public void MigrationOnlyAddsLayoutFieldsAndKeepsExistingDisplayDefaults()
    {
        var migration = new OlcPanelLayout();
        var columns = migration.UpOperations.Select(o => Assert.IsType<AddColumnOperation>(o))
            .ToDictionary(c => c.Name);
        Assert.All(columns.Values, c => Assert.Equal("olc_display", c.Table));
        Assert.Equal(4, columns.Count);
        Assert.True(columns["LayoutJson"].IsNullable);
        Assert.Equal(3, columns["DeploymentCount"].DefaultValue);
        Assert.Equal(true, columns["ShowCommitMessages"].DefaultValue);
        Assert.Equal(6, columns["ScheduleCount"].DefaultValue);
        Assert.All(migration.DownOperations, op =>
            Assert.Contains(Assert.IsType<DropColumnOperation>(op).Name, columns.Keys));
    }

    [Fact]
    public async Task LegacySettingsUseAutomaticLayoutAndCanResetAStoredLayout()
    {
        var previousClient = JsonSerializer.Deserialize<OlcDisplaySettings>("""
            {"theme":"local","showSchedule":true,"showTeachers":true,"showDeployments":true,"pageSeconds":15,"revision":0}
            """, JsonSerializerOptions.Web);
        Assert.Equal(OlcDisplaySettings.Default, previousClient);

        var controller = Control();
        var custom = OlcDisplaySettings.Default with
        {
            Layout = new(new(6, 0, 6, 12), new(0, 8, 6, 4), new(0, 0, 6, 8)),
            DeploymentCount = 12, ShowCommitMessages = false, ScheduleCount = 1
        };
        var saved = custom with { Revision = 1 };
        Assert.Equal(saved, Assert.IsType<OkObjectResult>(await controller.Put(custom, default)).Value);
        var screen = Screen(cookie: Unlock());
        var store = new OlcDisplayStore(db, clock);
        Assert.Equal(saved, Assert.IsType<JsonResult>(await screen.Settings(store, default)).Value);
        Assert.Equal(saved, Assert.IsType<ConflictObjectResult>(await controller.Put(previousClient!, default)).Value);
        var reset = OlcDisplaySettings.Default with { Revision = 1 };
        Assert.IsType<OkObjectResult>(await controller.Put(reset, default));
        Assert.Equal(reset with { Revision = 2 }, await store.ReadAsync(default));
    }

    [Fact]
    public async Task ChangesPersistAcrossRequestsAndStaleEditorsReceiveTheCurrentRevision()
    {
        var teacher = Control();
        var admin = Control("Admin");
        var initial = Assert.IsType<OlcDisplaySettings>(Assert.IsType<OkObjectResult>(await teacher.Get(default)).Value);
        Assert.Equal(OlcDisplaySettings.Default, initial);
        var update = initial with { Theme = "arcade", PageSeconds = 30, ShowTeachers = false, Message = "Workshop kl. 12" };
        var expected = update with { Revision = 1 };
        Assert.Equal(expected, Assert.IsType<OkObjectResult>(await teacher.Put(update, default)).Value);
        Assert.Equal(expected, Assert.IsType<ConflictObjectResult>(await admin.Put(initial, default)).Value);
        await using var other = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(db.Database.GetDbConnection()).Options);
        Assert.Equal(expected, await new OlcDisplayStore(other, clock).ReadAsync(default));
        Assert.Equal(expected with { Revision = 2 }, Assert.IsType<OkObjectResult>(await admin.Put(expected, default)).Value);
    }

    [Fact]
    public async Task TheSameExpiryAppliesOnEveryDisplayRegardlessOfTimeZone()
    {
        var control = Control("Teacher");
        var end = clock.Now.AddMinutes(15);
        var update = OlcDisplaySettings.Default with
        {
            Theme = "month", Message = "  Husk opladere  ", MessageUntil = end.ToOffset(TimeSpan.FromHours(1))
        };
        var stored = Assert.IsType<OlcDisplaySettings>(Assert.IsType<OkObjectResult>(await control.Put(update, default)).Value);
        Assert.Equal(TimeSpan.Zero, stored.MessageUntil!.Value.Offset);
        Assert.Equal("Husk opladere", stored.Message);
        clock.Now = end;
        Assert.Equal(stored with { Message = null, MessageUntil = null }, await new OlcDisplayStore(db, clock).ReadAsync(default));
    }

    [Fact]
    public async Task InvalidInputCannotChangeWhatTheScreenShows()
    {
        var control = Control();
        var settings = OlcDisplaySettings.Default;
        var layout = OlcLayout.Resolve(settings);
        foreach (var invalid in new[]
        {
            settings with { Theme = "unknown" },
            settings with { PageSeconds = 3 },
            settings with { DeploymentCount = 0 },
            settings with { DeploymentCount = 13 },
            settings with { ScheduleCount = 0 },
            settings with { ScheduleCount = 7 },
            settings with { Layout = layout with { Teachers = null! } },
            settings with { Layout = layout with { Teachers = new(6, 0, 5, 3) } },
            settings with { Layout = layout with { Deployments = new(7, 3, 5, 10) } },
            settings with { Layout = layout with { Schedule = new(int.MaxValue, 0, 7, 12) } },
            settings with { ShowTeachers = false, Layout = layout with { Teachers = new(0, 0, 3, 3) } },
            settings with { Revision = -1 },
            settings with { ShowSchedule = false, ShowTeachers = false, ShowDeployments = false },
            settings with { Message = "<b>Ny besked</b>" },
            settings with { Message = "Besked\nBesked" },
            settings with { Message = new string('a', 141) },
            settings with { Message = "Udløbet", MessageUntil = clock.Now }
        })
            Assert.IsType<BadRequestObjectResult>(await control.Put(invalid, default));
        Assert.Equal(settings, await new OlcDisplayStore(db, clock).ReadAsync(default));
    }
}
