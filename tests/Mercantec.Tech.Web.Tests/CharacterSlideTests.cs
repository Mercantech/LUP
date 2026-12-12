using Bunit;
using Mercantec.Tech.Contracts;
using CharacterDetail = Mercantec.Tech.Web.Pages.Characters.Detail;
using CharacterIndex = Mercantec.Tech.Web.Pages.Characters.Index;

namespace Mercantec.Tech.Web.Tests;

public sealed class CharacterSlideTests
{
    private static SlideDeck[] Decks =>
    [
        new("orm-ef-core", "ORM med Bilbo Backend", "Backend", "H1 og H2", "", ["Docker"], "cover.webp",
            [new("intro", "Introduktion", "intro.webp"), new("gem", "Gem", "gem.webp")])
            { CharacterSlugs = ["bilbo", "raymond"] },
        new("sql-select", "SELECT", "Database", "H1", "", [], "cover.webp",
            [new("select", "SELECT", "select.webp")]) { CharacterSlugs = ["raymond"] },
        new("andet", "Andre materialer", "Backend", "H1", "", ["Bilbo"], "cover.webp",
            [new("andet", "Andet", "andet.webp")])
    ];

    [Fact]
    public async Task One_request_for_all_cards_counts_sets_and_only_links_to_available_sections()
    {
        using var api = new CharacterQuizTestApi(decks: Decks);
        using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<CharacterIndex>();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".character-card-slides").Count));
        Assert.Contains("1 slidesæt", page.Find("a[href='/characters/bilbo#slides']").TextContent);
        Assert.Contains("2 slidesæt", page.Find("a[href='/characters/raymond#slides']").TextContent);
        Assert.Empty(page.FindAll(".character-card a a"));
        Assert.Equal(1, api.SlideRequests);
    }

    [Fact]
    public async Task Shared_deck_links_to_player_and_overview_and_follows_the_current_profile()
    {
        using var api = new CharacterQuizTestApi(decks: Decks);
        using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<CharacterDetail>(p => p.Add(c => c.Slug, "bilbo"));
        page.WaitForElement("#slides .slide-preview img");
        var entry = Assert.Single(page.FindAll("#slides article"));
        Assert.Equal("/slides/orm-ef-core", entry.QuerySelector(".start")!.GetAttribute("href"));
        Assert.Equal("/slides/orm-ef-core/oversigt", entry.QuerySelector(".open-index")!.GetAttribute("href"));
        Assert.Contains("Vis 2 slides", entry.TextContent);
        Assert.Contains("H1 og H2", entry.TextContent);
        page.Render(p => p.Add(c => c.Slug, "raymond"));
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("#slides article").Count));
        Assert.NotNull(page.Find("#slides a[href='/slides/orm-ef-core']"));
        Assert.NotNull(page.Find("#slides a[href='/slides/sql-select']"));
        Assert.Equal("Vis 1 slide", page.Find("#slides a[href='/slides/sql-select/oversigt']").TextContent.Trim());
        page.Render(p => p.Add(c => c.Slug, "whale"));
        Assert.Empty(page.FindAll("#slides"));
    }

    [Fact]
    public async Task Guest_cannot_request_or_see_private_decks()
    {
        using var api = new CharacterQuizTestApi(decks: Decks);
        using var context = await LearningUiTestContext.CreateAsync(api);
        await context.Auth.LogoutLocalAsync();
        var index = context.Render<CharacterIndex>();
        var detail = context.Render<CharacterDetail>(p => p.Add(c => c.Slug, "bilbo"));
        Assert.Empty(index.FindAll(".character-card-slides"));
        Assert.Empty(detail.FindAll("#slides"));
        Assert.Equal(0, api.SlideRequests);
    }

    [Fact]
    public async Task Signing_out_removes_the_section_from_an_open_profile()
    {
        using var api = new CharacterQuizTestApi(decks: Decks);
        using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<CharacterDetail>(p => p.Add(c => c.Slug, "bilbo"));
        page.WaitForElement("#slides");
        await page.InvokeAsync(() => context.Auth.LogoutLocalAsync());
        page.WaitForAssertion(() => Assert.Empty(page.FindAll("#slides")));
    }
}
