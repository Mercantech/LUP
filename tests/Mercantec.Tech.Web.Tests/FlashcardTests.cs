using Bunit;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.Public;
using IndexPage = Mercantec.Tech.Web.Pages.Flashcards.Index;

namespace Mercantec.Tech.Web.Tests;

public sealed class FlashcardTests
{
    [Fact]
    public void Practice_is_public_and_searchable()
    {
        Assert.True(PublicPageAccess.Allows("flashkort?karakter=raymond"));
        Assert.Contains(PublicGlobalSearch.Search("flashkort"), hit => hit.Href == "/flashkort");
    }

    [Fact]
    public void Student_can_choose_printed_numbers_and_repeat_only_missed_cards()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var page = context.Render<IndexPage>();
        var boxes = page.FindAll(".choose input");
        Assert.Equal(30, boxes.Count);
        boxes[0].Change(true);
        page.FindAll(".choose input")[29].Change(true);
        page.Find(".choose button").Click();
        Assert.Equal("A1", page.Find(".topline b").TextContent);
        page.Find(".playing-card").Click();
        Assert.Contains("id 7", page.Find(".reverse strong").TextContent);
        page.Find(".rating .secondary").Click();
        Assert.Equal("C10", page.Find(".topline b").TextContent);
        page.Find(".rating button").Click();
        page.Find(".rating .action").Click();
        Assert.Contains("1 af 2", page.Find(".results").TextContent);
        page.Find(".results .action").Click();
        Assert.Equal("A1", page.Find(".topline b").TextContent);
        Assert.Contains("1 af 1", page.Find(".status").TextContent);
    }
}
