using Bunit;
using Mercantec.Tech.Web.Characters;
using Mercantec.Tech.Web.Components;

namespace Mercantec.Tech.Web.Tests;

public sealed class ValentineDateGameTests
{
    [Fact]
    public void The_picker_uses_the_current_catalog_names_and_portraits_without_startup_JavaScript()
    {
        using var context = new BunitContext();
        var game = context.Render<ValentineDateGame>();
        var cards = game.FindAll("button[data-valentine-character]");
        Assert.Equal(CharacterCatalog.All.Count, cards.Count);
        foreach (var character in CharacterCatalog.All)
        {
            var card = game.Find($"button[data-valentine-character='{character.Slug}']");
            Assert.Equal("Inviter " + character.Name, card.GetAttribute("aria-label"));
            Assert.Contains(character.Name, card.TextContent);
            if (character.DisplayPortrait is { } portrait) Assert.Equal(portrait.Image, card.QuerySelector("img")!.GetAttribute("src"));
        }
        Assert.Equal("dialog", game.Find("button.valentine-launcher").GetAttribute("aria-haspopup"));
        Assert.Equal(game.Find("dialog").Id, game.Find("button.valentine-launcher").GetAttribute("aria-controls"));
        Assert.Single(game.FindAll("[data-valentine-close]"));
        Assert.Empty(context.JSInterop.Invocations);
    }

    [Fact]
    public void Three_choices_show_reactions_a_date_outcome_and_replay_or_change_character()
    {
        using var context = new BunitContext();
        var game = context.Render<ValentineDateGame>();
        game.Find("[data-valentine-character='raymond']").Click();
        Assert.Contains("Raymond", game.Find(".valentine-with").TextContent);
        Assert.Equal("0", game.Find("[role='meter']").GetAttribute("aria-valuenow"));
        foreach (var choice in new[] { "quiet", "honest", "pause" })
        {
            game.Find($"[data-valentine-choice='{choice}']").Click();
            Assert.Single(game.FindAll("[data-valentine-reaction] blockquote"));
            Assert.Empty(game.FindAll("[data-valentine-choice]"));
            game.Find("[data-valentine-continue]").Click();
        }
        Assert.Contains("En date mere?", game.Find("[data-valentine-outcome]").TextContent);
        Assert.Equal("6", game.Find("[role='meter']").GetAttribute("aria-valuenow"));
        Assert.Equal(3, game.FindAll(".valentine-memory li").Count);
        game.Find("[data-valentine-replay]").Click();
        Assert.Single(game.FindAll("[data-valentine-scene]"));
        Assert.Equal("0", game.Find("[role='meter']").GetAttribute("aria-valuenow"));
        Assert.Contains("Raymond", game.Find(".valentine-with").TextContent);
        game.Find(".valentine-back").Click();
        Assert.Equal(CharacterCatalog.All.Count, game.FindAll("[data-valentine-character]").Count);
    }

    [Fact]
    public void A_failed_portrait_gets_a_readable_character_fallback_instead_of_a_broken_image()
    {
        using var context = new BunitContext();
        var game = context.Render<ValentineDateGame>();
        var character = CharacterCatalog.All.First(item => item.DisplayPortrait is not null);
        game.Find($"[data-valentine-character='{character.Slug}'] img").TriggerEvent("onerror", EventArgs.Empty);
        Assert.Empty(game.FindAll($"[data-valentine-character='{character.Slug}'] img"));
        Assert.False(string.IsNullOrWhiteSpace(game.Find($"[data-valentine-character='{character.Slug}'] .valentine-portrait-fallback").TextContent));
        game.Find($"[data-valentine-character='{character.Slug}']").Click();
        Assert.Single(game.FindAll(".valentine-hero-fallback"));
    }
}
