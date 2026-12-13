using Bunit;
using Mercantec.Tech.Web.Components;

namespace Mercantec.Tech.Web.Tests;

public sealed class SamspilStoriesTests : BunitContext
{
    [Fact]
    public void All_48_stories_have_their_own_caption_question_and_accessible_illustration()
    {
        var quotes = new HashSet<string>();
        var prompts = new HashSet<string>();
        var descriptions = new HashSet<string>();
        var reader = Render<SamspilStories>(p => p.Add(c => c.Code, "XXXX"));
        Assert.Empty(reader.FindAll(".story-scene"));
        var codes = reader.FindAll("option").Skip(1).Select(o => o.GetAttribute("value")!).ToArray();
        Assert.Equal(16, codes.Length);
        foreach (var code in codes)
        {
            reader.Find("select").Change(code);
            var profile = SamspilCopy.For(code);
            var index = Assert.Single(profile.Portraits);
            Assert.Equal($"--column:{index % 4};--row:{index / 4}", reader.Find(".story-reader").GetAttribute("style"));
            Assert.Contains(profile.Name, reader.Find(".story-text").TextContent);
            for (int i = 0; i < 3; i++)
            {
                reader.FindAll(".story-choices button")[i].Click();
                var scene = reader.Find(".story-scene");
                Assert.True(quotes.Add(scene.QuerySelector("blockquote")!.TextContent));
                var prompt = scene.QuerySelector("p")!.TextContent;
                Assert.EndsWith("?", prompt);
                Assert.True(prompts.Add(prompt));
                var image = reader.Find(".story-scene img");
                Assert.True(descriptions.Add(image.GetAttribute("alt")!));
                Assert.Equal($"/images/samspil-situationer-{i + 1}.webp", image.GetAttribute("src"));
            }
        }
        Assert.Equal(48, quotes.Count);
    }

    [Fact]
    public void Cv_reader_opens_on_request_and_compares_matching_narrators_in_the_same_situation()
    {
        var reader = Render<SamspilStories>(p => p.Add(c => c.Code, "XNTP").Add(c => c.Collapsible, true));
        Assert.Empty(reader.FindAll("img"));
        reader.Find(".story-toggle").Click();
        Assert.Equal(["", "INTP", "ENTP"], reader.FindAll("option").Select(o => o.GetAttribute("value")!).ToArray());
        reader.Find("select").Change("ENTP");
        reader.FindAll(".story-choices button")[1].Click();
        Assert.Contains("Fire knapper", reader.Find("h4").TextContent);
        reader.Find("select").Change("INTP");
        Assert.Contains("billet", reader.Find("h4").TextContent);
        reader.Find(".story-toggle").Click();
        Assert.Empty(reader.FindAll(".story-scene"));
        reader.Find(".story-toggle").Click();
        Assert.Contains("billet", reader.Find("h4").TextContent);
    }
}
