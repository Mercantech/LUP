using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;
using Mercantec.Tech.Web.KnowledgeChecks;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class HoldClassQuizTests
{
    [Theory]
    [InlineData(true, true, "/videnstjek/live/435812/vaert")]
    [InlineData(true, false, "/spil/435812")]
    [InlineData(false, false, "/spil/435812")]
    [InlineData(false, true, "/spil/435812")] // Teacher previewing the pupil's tab.
    public void TabOffersTheRightActionsForTheCurrentViewer(bool manage, bool host, string roomLink)
    {
        var hold = Guid.NewGuid();
        using var context = new BunitContext();
        using var http = new HttpClient(new Rooms(hold, host)) { BaseAddress = new Uri("https://lup.test/api/") };
        context.Services.AddSingleton(new LiveKnowledgeCheckClient(http));
        var tab = context.Render<HoldClassQuiz>(p => p.Add(c => c.HoldId, hold).Add(c => c.CanManage, manage));
        tab.WaitForAssertion(() => Assert.Equal(roomLink, tab.Find(".quiz-room a").GetAttribute("href")));
        var links = tab.FindAll("a").Select(a => a.GetAttribute("href")).ToArray();
        Assert.Equal(manage, links.Contains($"/videnstjek/rediger/ny?hold={hold:D}"));
        Assert.Equal(manage, links.Contains($"/videnstjek/live?hold={hold:D}"));
        Assert.Equal(manage, links.Contains($"/videnstjek/rediger/ny?hold={hold:D}&eksempel=sprog"));
    }

    private sealed class Rooms(Guid hold, bool host) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal($"/api/knowledge-checks/live/holds/{hold:D}", request.RequestUri?.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new[] { new HoldQuizRoom("435812", "Gæt sproget", host) })
            });
        }
    }
}
