using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Pages.Slides;

namespace Mercantec.Tech.Web.Tests;

public sealed class SqlJoinsLessonTests
{
    [Theory]
    [InlineData(null, 1)]
    [InlineData("sql-joins", 1)]
    [InlineData("order-by", 0)]
    public async Task Only_join_material_links_to_the_interactive_lesson(string? slug, int expected)
    {
        static SlideDeck Deck(string id) => new(id, id, "SQL", "H1", "", [], "cover.webp",
            [new("intro", "Introduktion", "cover.webp")]);
        using var api = new CharacterQuizTestApi(decks: [Deck("sql-joins"), Deck("order-by")]);
        using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<Gallery>(p => p.Add(c => c.Slug, slug));
        page.WaitForElement(".slide-grid");
        var links = page.FindAll("a[href='/sql/joins.html']");
        Assert.Equal(expected, links.Count);
        Assert.All(links, link => Assert.Equal("_blank", link.GetAttribute("target")));
    }
}
