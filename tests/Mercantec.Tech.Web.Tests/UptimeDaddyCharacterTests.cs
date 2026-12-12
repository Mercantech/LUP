using Bunit;
using Mercantec.Tech.Web.Characters;
using Mercantec.Tech.Web.Public;
using CharacterDetail = Mercantec.Tech.Web.Pages.Characters.Detail;

namespace Mercantec.Tech.Web.Tests;

public sealed class UptimeDaddyCharacterTests
{
    [Fact]
    public async Task ProfileLeadsFromDanielsDesignToTheMonitoringMaterials()
    {
        var id = Guid.NewGuid();
        using var api = new CharacterQuizTestApi("uptimedaddy",
            [new(id, "Fra alarm til stabil drift", "Monitorering og logning", 6, 6, "Begynder")]);
        using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<CharacterDetail>(p => p.Add(x => x.Slug, "uptimedaddy"));
        var character = CharacterCatalog.Find("uptimedaddy")!;

        Assert.Equal("UptimeDaddy", page.Find("h1").TextContent.Trim());
        Assert.Contains("Daniel har skabt det originale design", page.Find(".character-description").TextContent);
        var link = page.Find(".character-links a[href='https://uptimedaddy.mercantec.tech/']");
        Assert.Contains("Besøg UptimeDaddy", link.TextContent);
        Assert.Contains("noopener", link.GetAttribute("rel"));
        Assert.Equal("Driftsslottet", page.Find("#character-home-title").TextContent);
        Assert.Contains("6 spørgsmål", page.WaitForElement(".character-quizzes").TextContent);
        Assert.Equal(4, page.FindAll(".character-appearance-picker button").Count);
        Assert.Equal(48, page.FindAll(".character-reactions figure").Count);
        Assert.Equal(6, page.FindAll(".character-scenes figure").Count);
        Assert.Equal(3, page.FindAll(".character-animation-card").Count);
        Assert.Equal(16, page.FindAll(".character-gallery figure").Count);
        Assert.Equal(4, character.Illustrations.Count(item => item.Stage == "4. UptimeDaddy"));
        Assert.All(character.Illustrations, item =>
        {
            Assert.NotEmpty(item.Explanation);
            Assert.NotEmpty(item.Sources);
        });
        Assert.Contains(PublicCatalog.Search("Driftsslottet"), item => item.Href == character.Path);
    }

    [Fact]
    public async Task ExploringAnIncidentPreservesTheChosenPortraitAndSearch()
    {
        using var api = new CharacterQuizTestApi();
        using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<CharacterDetail>(p => p.Add(x => x.Slug, "uptimedaddy"));
        page.FindAll(".character-appearance-picker button")[2].Click();
        page.Find("#character-illustration-search").Input("503");
        var illustrations = page.FindAll(".character-gallery figure").Count;
        Assert.InRange(illustrations, 1, 15);
        page.Find(".character-animation-actions button").Click();
        Assert.EndsWith("/response.gif", page.Find(".character-animation-screen img").GetAttribute("src"));
        page.Find(".character-animation-actions button").Click();
        Assert.EndsWith("/response.png", page.Find(".character-animation-screen img").GetAttribute("src"));
        Assert.Equal(illustrations, page.FindAll(".character-gallery figure").Count);
        Assert.EndsWith("/loganalyse.webp", page.Find(".character-main-art img").GetAttribute("src"));
    }
}
