using Bunit;
using Mercantec.Tech.Web.Characters;
using Mercantec.Tech.Web.Public;
using CharacterDetail = Mercantec.Tech.Web.Pages.Characters.Detail;

namespace Mercantec.Tech.Web.Tests;

public sealed class KnudCharacterTests
{
    [Fact]
    public async Task FromTheIglooToLinuxHistoryAndTheTemperatureQuiz()
    {
        var id = Guid.NewGuid();
        using var api = new CharacterQuizTestApi("knud",
            [new(id, "Temperaturerne i Knuds iglo", "Linux, filer og tjenester", 6, 6, "Begynder")]);
        using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<CharacterDetail>(p => p.Add(x => x.Slug, "knud"));
        var knud = CharacterCatalog.Find("knud")!;

        Assert.Equal("Knud Kernal", page.Find("h1").TextContent.Trim());
        Assert.Contains("Knud Thompson Ritchie Tanenbaum Torvalds Kernal", page.Find(".character-description").TextContent);
        Assert.Contains("/home/knud", page.Find("#character-home-title").TextContent);
        Assert.Equal(2, page.FindAll(".character-residence figure").Count);
        var history = page.Find(".character-features");
        foreach (var name in new[] { "Ken Thompson", "Dennis Ritchie", "Andrew S. Tanenbaum", "Linus Torvalds", "GNU" })
            Assert.Contains(name, history.TextContent);
        Assert.Equal(4, history.QuerySelectorAll("a[rel~='noopener']").Length);
        Assert.Equal(2, knud.Scenes.Count(scene => scene.Alt.Contains("Linus Torvalds")));
        Assert.Equal(6, page.FindAll(".character-scenes figure").Count);
        Assert.Equal(48, page.FindAll(".character-reactions figure").Count);
        Assert.Equal(16, page.FindAll(".character-gallery figure").Count);
        Assert.Equal(16, page.FindAll(".character-collaborations figure").Count);
        Assert.Equal(3, page.FindAll(".character-animation-card").Count);
        Assert.Equal(4, page.FindAll(".character-appearance-picker button").Count);
        Assert.All(knud.Illustrations, item =>
        {
            Assert.NotEmpty(item.Explanation);
            Assert.NotEmpty(item.Sources);
        });
        var quiz = page.WaitForElement(".character-quiz");
        Assert.Contains("6 spørgsmål", quiz.TextContent);
        Assert.Contains($"/videnstjek/{id}?karakter=knud", Uri.UnescapeDataString(quiz.QuerySelector("a")!.GetAttribute("href")!));
        Assert.Contains(PublicCatalog.Search("Natroden"), hit => hit.Href == knud.Path);
        Assert.Contains(PublicCatalog.Search("Tanenbaum"), hit => hit.Href == knud.Path);
    }

    [Fact]
    public async Task RevealingAndLeavingNatrodenPreservesTheStudentsPlace()
    {
        using var api = new CharacterQuizTestApi();
        using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<CharacterDetail>(p => p.Add(x => x.Slug, "knud"));
        page.Find("#character-illustration-search").Input("systemd");
        var count = page.FindAll(".character-gallery figure").Count;
        Assert.InRange(count, 1, 15);
        page.Find("#character-reactions-title-search").Input("Natroden");
        page.FindAll(".character-appearance-picker button")[3].Click();
        Assert.EndsWith("/natroden.webp", page.Find(".character-main-art img").GetAttribute("src"));
        Assert.Contains("Natroden", page.Find(".character-subtitle").TextContent);
        Assert.Contains("whoami", page.Find(".character-description").TextContent);
        var card = page.FindAll(".character-animation-card")[2];
        card.QuerySelector("button")!.Click();
        Assert.EndsWith("/forbindelse.gif", page.FindAll(".character-animation-screen img")[2].GetAttribute("src"));
        page.FindAll(".character-animation-actions button")[2].Click();
        Assert.EndsWith("/forbindelse.png", page.FindAll(".character-animation-screen img")[2].GetAttribute("src"));
        page.Find(".character-appearance-picker button").Click();
        Assert.Contains("Thompson", page.Find(".character-description").TextContent);
        Assert.Equal(count, page.FindAll(".character-gallery figure").Count);
        Assert.Equal(2, page.FindAll(".character-reactions figure").Count);
    }
}
