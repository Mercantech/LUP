using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Pages.Ctf;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class CtfLabsTests
{
    private sealed class LabsApi(bool configured, bool web, bool terminal) : HttpMessageHandler
    {
        private readonly Guid id = Guid.NewGuid();
        internal bool Saved;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            var now = DateTime.UtcNow;
            if (req.RequestUri!.AbsolutePath.EndsWith("/save"))
            {
                Assert.Contains(id.ToString(), req.RequestUri.Query);
                Saved = true;
            }
            var status = new CtfLabStatus(id, configured ? "active" : "stopped", configured, web, terminal,
                now.AddMinutes(3), now.AddMinutes(3), Saved ? now : null, false, 10, 30, 1, now, true);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(status) });
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Respects_allowed_tools_shows_warning_and_saves_shared_folder(bool web, bool terminal)
    {
        using var api = new LabsApi(true, web, terminal);
        await using var ctx = new BunitContext();
        ctx.Services.AddSingleton(new HttpClient(api) { BaseAddress = new("http://localhost/api/") });
        var view = ctx.Render<CtfLabsSession>(p => p.Add(c => c.ActivityId, Guid.NewGuid()));
        view.WaitForAssertion(() => Assert.Contains("Fælles for teamet", view.Markup));
        Assert.Contains("lukker snart", view.Markup);
        var buttons = view.FindAll("button").Select(b => b.TextContent).ToArray();
        Assert.Equal(web, buttons.Contains("Åbn webapp"));
        Assert.Equal(terminal, buttons.Contains("Åbn terminal"));
        Assert.DoesNotContain("Forlæng", view.Markup);
        view.FindAll("button").Single(b => b.TextContent == "Gem nu").Click();
        view.WaitForAssertion(() => Assert.Single(view.FindAll("a[href='/ctf/miljoer#arbejdsfiler']")));
        Assert.True(api.Saved);
    }

    [Fact]
    public async Task Disconnected_controller_does_not_offer_start()
    {
        using var api = new LabsApi(false, true, true);
        await using var ctx = new BunitContext();
        ctx.Services.AddSingleton(new HttpClient(api) { BaseAddress = new("http://localhost/api/") });
        var view = ctx.Render<CtfLabsSession>(p => p.Add(c => c.ActivityId, Guid.NewGuid()));
        view.WaitForAssertion(() => Assert.Contains("ikke tilsluttet", view.Markup));
        Assert.Empty(view.FindAll("button"));
    }
}
