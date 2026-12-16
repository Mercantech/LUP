using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Pages.Slides;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class SqlJoinsLessonTests
{
    private static SlideDeck Deck(string id) => new(id, id, "SQL", "H1", "", [], "cover.webp",
        [new("intro", "Introduktion", "cover.webp")]);

    [Theory]
    [InlineData(null, 1)]
    [InlineData("sql-joins", 1)]
    [InlineData("order-by", 0)]
    public async Task Only_join_material_links_to_the_interactive_lesson(string? slug, int expected)
    {
        using var api = new CharacterQuizTestApi(decks: [Deck("sql-joins"), Deck("order-by")]);
        using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<Gallery>(p => p.Add(c => c.Slug, slug));
        page.WaitForElement(".slide-grid");
        var links = page.FindAll("a[href='/sql/joins.html']");
        Assert.Equal(expected, links.Count);
        Assert.All(links, link => Assert.Equal("_blank", link.GetAttribute("target")));
    }

    [Theory]
    [InlineData("sql-joins", 1)]
    [InlineData("order-by", 0)]
    public void Player_offers_the_lesson_in_a_new_tab_only_for_the_join_deck(string slug, int expected)
    {
        using var context = new BunitContext();
        using var http = new HttpClient(new PlayerApi(slug)) { BaseAddress = new Uri("https://app.example/api/") };
        context.Services.AddSingleton(http);
        context.JSInterop.SetupModule("./js/slides-player.js?v=2").Mode = JSRuntimeMode.Loose;
        var page = context.Render<Player>(p => p.Add(c => c.Slug, slug));
        page.WaitForElement(".player-bar");
        Assert.Equal("allow-scripts", page.Find("iframe").GetAttribute("sandbox"));
        var links = page.FindAll(".player-bar a[href='/sql/joins.html']");
        Assert.Equal(expected, links.Count);
        Assert.All(links, link =>
        {
            Assert.Equal("_blank", link.GetAttribute("target"));
            Assert.Equal("noopener", link.GetAttribute("rel"));
            Assert.Contains("ny fane", link.GetAttribute("aria-label"));
        });
    }

    private sealed class PlayerApi(string slug) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => Task.FromResult(new HttpResponseMessage
            {
                Content = request.RequestUri!.AbsolutePath switch
                {
                    "/api/slides" => JsonContent.Create(new[] { Deck(slug) }),
                    var path when path == $"/api/slides/{slug}/document" => new StringContent("<main></main>"),
                    _ => throw new InvalidOperationException(request.RequestUri.ToString())
                }
            });
    }
}
