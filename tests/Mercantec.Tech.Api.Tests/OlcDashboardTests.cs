using Mercantec.Tech.Api.Controllers;
using Mercantec.Tech.Api.Olc;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Mercantec.Tech.Api.Tests;

public class OlcDashboardTests
{
    private readonly EphemeralDataProtectionProvider provider = new();
    private readonly TestFeed feed = new();

    private sealed class TestFeed : IOlcFeed
    {
        public int Reads { get; private set; }
        public Task<OlcDashboard> ReadAsync(CancellationToken ct)
        {
            Reads++;
            return Task.FromResult(new OlcDashboard(DateTimeOffset.UtcNow, new(null, null, true),
                new(null, null, true), new(null, null, true), new(null, null, true)));
        }
    }

    private OlcDashboardController Create(string code, string? cookie = null)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Olc:DashboardCode"] = code }).Build();
        var context = new DefaultHttpContext();
        if (cookie != null) context.Request.Headers.Cookie = cookie;
        return new OlcDashboardController(config, provider)
        {
            ControllerContext = new ControllerContext { HttpContext = context }
        };
    }

    [Fact]
    public async Task MissingOrWrongCodeDoesNotGrantAccess()
    {
        var page = Create("example");
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(await page.Get(feed, default)).StatusCode);
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(page.Unlock("wrong")).StatusCode);
        Assert.False(page.Response.Headers.ContainsKey("Set-Cookie"));
        Assert.Equal(503, Assert.IsType<StatusCodeResult>(Create("").Unlock("")).StatusCode);
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(await Create("example", "lup-olc=invalid").Get(feed, default)).StatusCode);
        var expired = provider.CreateProtector("LUP.OLC.Dashboard.v1").ToTimeLimitedDataProtector()
            .Protect(System.Security.Cryptography.SHA256.HashData("example"u8), DateTimeOffset.UtcNow.AddMinutes(-1));
        var old = Create("example", "lup-olc=" + Convert.ToBase64String(expired));
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(await old.Get(feed, default)).StatusCode);
        Assert.Equal(0, feed.Reads);
    }

    [Fact]
    public async Task BrowserTicketWorksUntilCodeChanges()
    {
        var page = Create("example");
        Assert.IsType<NoContentResult>(page.Unlock("example"));
        var header = page.Response.Headers.SetCookie.ToString();
        Assert.Contains("httponly", header.ToLowerInvariant());
        Assert.Contains("secure", header.ToLowerInvariant());
        var cookie = header.Split(';')[0];
        Assert.IsType<OlcDashboard>(Assert.IsType<JsonResult>(await Create("example", cookie).Get(feed, default)).Value);
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(await Create("changed", cookie).Get(feed, default)).StatusCode);
        Assert.Equal(1, feed.Reads);
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task CacheExpiresFromLastSuccessAndRecoversAutomatically()
    {
        var clock = new Clock();
        var cache = new OlcCache<string>();
        var attempts = 0;
        var available = true;
        Task<OlcSource<string>> Read() => cache.ReadAsync(clock, _ =>
        {
            attempts++;
            return available ? Task.FromResult("online") : throw new HttpRequestException();
        }, _ => { }, default);

        var first = await Read();
        Assert.False(first.Stale);
        available = false;
        Assert.Equal(first, await Read());
        Assert.Equal(1, attempts);
        clock.Now = clock.Now.AddSeconds(299);
        var stale = await Read();
        Assert.True(stale.Stale);
        Assert.Equal(first.Data, stale.Data);
        Assert.Equal(first.UpdatedAt, stale.UpdatedAt);
        clock.Now = clock.Now.AddSeconds(1);
        Assert.Null((await Read()).Data);
        clock.Now = clock.Now.AddSeconds(30);
        available = true;
        Assert.False((await Read()).Stale);
    }
}
