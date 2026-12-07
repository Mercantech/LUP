using Mercantec.Tech.Web.Characters;
using Mercantec.Tech.Web.Games;

namespace Mercantec.Tech.Web.Tests;

public sealed class ValentineDateStoryTests
{
    [Fact]
    public void The_same_invitation_receives_a_character_specific_reaction_and_affinity()
    {
        var playful = ValentineDateStory.Begin(CharacterCatalog.Find("lupp")!);
        var quiet = ValentineDateStory.Begin(CharacterCatalog.Find("raymond")!);
        Assert.True(playful.Choose("quiet")); Assert.True(quiet.Choose("quiet"));
        Assert.NotEqual(playful.Reaction!.Reaction, quiet.Reaction!.Reaction);
        Assert.Equal(1, playful.Chemistry); Assert.Equal(2, quiet.Chemistry);
        Assert.Contains("relation", quiet.Reaction.Reaction);
    }

    [Theory]
    [InlineData("play", "brik")]
    [InlineData("explore", "skilt")]
    [InlineData("quiet", "kage")]
    public void The_first_plan_changes_the_later_scene_and_its_choices(string plan, string expected)
    {
        var session = ValentineDateStory.Begin(CharacterCatalog.Find("lupp")!);
        session.Choose(plan); session.Continue(); session.Choose("honest"); session.Continue();
        Assert.Contains(expected, session.Scene.Narration, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(3, session.Scene.Choices.Count);
        Assert.Equal(plan, session.Plan);
    }

    [Fact]
    public void Earlier_honesty_is_remembered_in_the_last_reply()
    {
        var honest = ValentineDateStory.Begin(CharacterCatalog.Find("bee")!);
        honest.Choose("explore"); honest.Continue(); honest.Choose("honest"); honest.Continue(); honest.Choose("ask");
        var listening = ValentineDateStory.Begin(CharacterCatalog.Find("bee")!);
        listening.Choose("explore"); listening.Continue(); listening.Choose("listen"); listening.Continue(); listening.Choose("ask");
        Assert.Contains("nervøs", honest.Reaction!.Reaction);
        Assert.DoesNotContain("nervøs", listening.Reaction!.Reaction);
    }

    [Theory]
    [InlineData("play", "honest", "invent", "En date mere?", 6)]
    [InlineData("play", "listen", "pause", "Der var noget i luften", 4)]
    [InlineData("quiet", "showoff", "ask", "En god ny ven", 2)]
    public void The_choices_produce_different_date_outcomes(string first, string second, string third, string title, int hearts)
    {
        var session = ValentineDateStory.Begin(CharacterCatalog.Find("lupp")!);
        foreach (var choice in new[] { first, second, third }) { Assert.True(session.Choose(choice)); session.Continue(); }
        Assert.True(session.Complete); Assert.Equal(title, session.Outcome.Title); Assert.Equal(hearts, session.Chemistry);
        Assert.Equal(3, session.Decisions.Count); Assert.Contains("LUPP", session.Outcome.Dialogue);
    }

    [Fact]
    public void Unknown_or_duplicate_answers_cannot_advance_the_story_or_gain_chemistry()
    {
        var session = ValentineDateStory.Begin(CharacterCatalog.All[0]);
        session.Continue(); Assert.Equal(0, session.SceneIndex);
        Assert.False(session.Choose("not-a-choice")); Assert.Empty(session.Decisions); Assert.Equal(0, session.Chemistry);
        Assert.True(session.Choose("play")); var warmth = session.Chemistry;
        Assert.False(session.Choose("quiet")); Assert.Equal(warmth, session.Chemistry); Assert.Single(session.Decisions);
        session.Continue(); session.Choose("honest"); session.Continue(); session.Choose("invent"); session.Continue();
        Assert.False(session.Choose("invent")); Assert.Equal(3, session.Decisions.Count);
    }

    [Fact]
    public void New_catalog_characters_have_a_playable_fallback_without_a_duplicate_cast_list()
    {
        var future = new CharacterProfile("nova", "Nova", "Fiktiv guide", "LUP", false, "Ny figur", "En ny bekendt", ["Rumting"], [], [], []);
        var session = ValentineDateStory.Begin(future);
        Assert.Same(future, session.Character); Assert.Contains("Rumting", session.Scene.Dialogue);
        session.Choose("explore"); session.Continue(); session.Choose("listen"); session.Continue(); session.Choose("ask"); session.Continue();
        Assert.True(session.Complete); Assert.Contains("Nova", session.Outcome.Dialogue);
    }

    [Fact]
    public void Every_catalog_character_and_every_three_choice_path_finishes_with_bounded_chemistry()
    {
        foreach (var character in CharacterCatalog.All)
        foreach (var plan in new[] { "play", "explore", "quiet" })
        foreach (var conversation in new[] { "listen", "honest", "showoff" })
        foreach (var surprise in new[] { "invent", "ask", "pause" })
        {
            var session = ValentineDateStory.Begin(character);
            foreach (var choice in new[] { plan, conversation, surprise })
            {
                Assert.False(string.IsNullOrWhiteSpace(session.Scene.Dialogue));
                Assert.True(session.Choose(choice)); Assert.False(string.IsNullOrWhiteSpace(session.Reaction!.Reaction)); session.Continue();
            }
            Assert.True(session.Complete); Assert.InRange(session.Chemistry, 0, 6);
            Assert.Equal(3, session.Decisions.Count); Assert.False(string.IsNullOrWhiteSpace(session.Outcome.Description));
        }
    }
}
