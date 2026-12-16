using System.Security.Claims;
using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Olc;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Mercantec.Tech.Api.Tests;

public sealed class OlcControlTests : IAsyncLifetime
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly Clock clock = new();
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

    [Fact]
    public async Task ADisplayTicketOnlyAllowsReadingAndChangingTheCodeRevokesIt()
    {
        var protection = new EphemeralDataProtectionProvider();
        OlcDashboardController Screen(string code) => new(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Olc:DashboardCode"] = code }).Build(), protection)
            { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };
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
        }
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
        foreach (var invalid in new[]
        {
            settings with { Theme = "unknown" },
            settings with { PageSeconds = 3 },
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
