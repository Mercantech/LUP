using Mercantec.Tech.Api.Controllers;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Mercantec.Tech.Api.Tests;

public class OlcDashboardTests
{
    private readonly EphemeralDataProtectionProvider provider = new();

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
    public void MissingOrWrongCodeDoesNotGrantAccess()
    {
        var page = Create("example");
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(page.Get()).StatusCode);
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(page.Unlock("wrong")).StatusCode);
        Assert.False(page.Response.Headers.ContainsKey("Set-Cookie"));
        Assert.Equal(503, Assert.IsType<StatusCodeResult>(Create("").Unlock("")).StatusCode);
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(Create("example", "lup-olc=invalid").Get()).StatusCode);
    }

    [Fact]
    public void BrowserTicketWorksUntilCodeChanges()
    {
        var page = Create("example");
        Assert.IsType<JsonResult>(page.Unlock("example"));
        var header = page.Response.Headers.SetCookie.ToString();
        Assert.Contains("httponly", header.ToLowerInvariant());
        Assert.Contains("secure", header.ToLowerInvariant());
        var cookie = header.Split(';')[0];
        Assert.IsType<JsonResult>(Create("example", cookie).Get());
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(Create("changed", cookie).Get()).StatusCode);
    }
}
