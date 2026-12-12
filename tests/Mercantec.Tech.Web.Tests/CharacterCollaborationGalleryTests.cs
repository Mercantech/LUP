using System.Reflection;
using Bunit;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.Characters;
using Mercantec.Tech.Web.Demo;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using CharacterIndex = Mercantec.Tech.Web.Pages.Characters.Index;
using CharacterDetail = Mercantec.Tech.Web.Pages.Characters.Detail;
using GalleryPage = Mercantec.Tech.Web.Pages.Characters.Collaborations;
using LibraryPage = Mercantec.Tech.Web.Pages.Library;

namespace Mercantec.Tech.Web.Tests;

public sealed class CharacterCollaborationGalleryTests
{
    private const string GalleryPath = "/characters/collaborations";

    [Fact]
    public async Task Public_gallery_shows_each_scene_once_with_its_original_and_both_profiles()
    {
        Assert.True(PublicPageAccess.Allows(GalleryPath));
        Assert.Contains(typeof(GalleryPage).GetCustomAttributes<RouteAttribute>(),
            route => route.Template == GalleryPath);
        using var api = new CharacterQuizTestApi();
        using var context = await CreateAnonymousContext(api);
        context.Services.GetRequiredService<NavigationManager>().NavigateTo(GalleryPath);
        var page = context.Render<GalleryPage>();
        var scenes = CharacterCatalog.All.SelectMany(character => character.Collaborations)
            .DistinctBy(scene => scene.Id).ToArray();

        Assert.Equal("Når fagene mødes", page.Find("h1").TextContent.Trim());
        Assert.NotEmpty(scenes);
        Assert.Equal(scenes.Length, page.FindAll("img[src^='/images/characters/collaborations/']").Count);
        foreach (var scene in scenes)
        {
            var card = Assert.Single(page.FindAll($"[id='{scene.Anchor}']"));
            var image = Assert.Single(card.QuerySelectorAll($"a[href='{scene.Image}'] img"));
            Assert.Equal(scene.Preview, image.GetAttribute("src"));
            Assert.Equal(scene.Alt, image.GetAttribute("alt"));
            var download = Assert.Single(card.QuerySelectorAll("a[download]"));
            Assert.Equal(scene.Image, download.GetAttribute("href"));
            Assert.Equal($"{scene.Id}.png", download.GetAttribute("download"));

            Assert.Equal(scene.ParticipantSlugs.Count, card.QuerySelectorAll(".character-collaboration-links a").Length);
            foreach (var slug in scene.ParticipantSlugs)
            {
                var character = CharacterCatalog.Find(slug)!;
                var participantLink = Assert.Single(card.QuerySelectorAll($"a[href='{character.Path}#{scene.Anchor}']"));
                Assert.Contains(character.Name, participantLink.TextContent, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public async Task UptimeDaddy_has_one_duet_per_guest_and_one_shared_castle_portrait()
    {
        using var api = new CharacterQuizTestApi();
        using var context = await CreateAnonymousContext(api);
        var gallery = context.Render<GalleryPage>();
        gallery.Find("#collaboration-character").Change("uptimedaddy");

        var scenes = CharacterCatalog.Find("uptimedaddy")!.Collaborations;
        var group = Assert.Single(scenes, scene => scene.Id == "uptimedaddy-driftsslottet");
        var guests = group.ParticipantSlugs.Where(slug => slug != "uptimedaddy").ToHashSet();
        Assert.Equal(14, guests.Count);
        Assert.Equal(17, gallery.FindAll("figure[id^='collaboration-']").Count);
        Assert.DoesNotContain("knud", group.ParticipantSlugs);
        Assert.All(scenes, scene => Assert.NotNull(scene.Exercise));
        foreach (var guest in guests)
        {
            var pair = Assert.Single(scenes, scene => scene.ParticipantSlugs.Count == 2 && scene.ParticipantSlugs.Contains(guest));
            Assert.Contains(pair, CharacterCatalog.Find(guest)!.Collaborations);
            Assert.Single(gallery.FindAll($"#{pair.Anchor}"));
        }

        var groupLinks = gallery.Find($"#{group.Anchor} details.collaboration-participants");
        Assert.False(groupLinks.HasAttribute("open"));
        Assert.Equal(15, groupLinks.QuerySelectorAll("a").Length);
        var host = context.Render<CharacterDetail>(p => p.Add(c => c.Slug, "uptimedaddy"));
        var guestLinks = host.Find($"#{group.Anchor} .character-collaboration-links");
        Assert.Equal(14, guestLinks.QuerySelectorAll("a").Length);
        Assert.Null(guestLinks.QuerySelector("a[href^='/characters/uptimedaddy#']"));
    }

    [Fact]
    public async Task Knud_meets_each_igloo_guest_once_and_shares_an_exercise_on_both_profiles()
    {
        using var api = new CharacterQuizTestApi();
        using var context = await CreateAnonymousContext(api);
        var gallery = context.Render<GalleryPage>();
        gallery.Find("#collaboration-character").Change("knud");

        var scenes = CharacterCatalog.Find("knud")!.Collaborations;
        var igloo = Assert.Single(scenes, scene => scene.Id == "knud-igloen");
        Assert.Equal(16, igloo.ParticipantSlugs.Distinct().Count());
        Assert.Equal(16, gallery.FindAll("figure[id^='collaboration-']").Count);
        Assert.Equal(16, gallery.FindAll($"#{igloo.Anchor} .character-collaboration-links a").Count);
        foreach (var guest in igloo.ParticipantSlugs.Where(slug => slug != "knud"))
        {
            var pair = Assert.Single(scenes, scene => scene.ParticipantSlugs.Count == 2 && scene.ParticipantSlugs.Contains(guest));
            var partner = CharacterCatalog.Find(guest)!;
            Assert.Contains(pair, partner.Collaborations);
            Assert.Contains(igloo, partner.Collaborations);
        }

        var pairId = "collaboration-knud-uptimedaddy";
        foreach (var slug in new[] { "knud", "uptimedaddy" })
        {
            var page = context.Render<CharacterDetail>(p => p.Add(c => c.Slug, slug));
            var pair = page.Find($"#{pairId}");
            var partner = slug == "knud" ? "uptimedaddy" : "knud";
            Assert.NotNull(pair.QuerySelector($"a[href='/characters/{partner}#{pairId}']"));
            Assert.Contains("service.log", pair.QuerySelector(".character-collaboration-command")!.TextContent);
            Assert.Contains("99 °C", pair.QuerySelector(".character-collaboration-answer")!.TextContent);
        }
        Assert.All(scenes, scene =>
        {
            var exercise = Assert.IsType<CharacterCollaborationExercise>(scene.Exercise);
            Assert.False(string.IsNullOrWhiteSpace(exercise.ExpectedResult));
            var setup = gallery.Find($"#{scene.Anchor} details.character-collaboration-setup");
            Assert.False(setup.HasAttribute("open"));
            Assert.Contains("mktemp -d", setup.TextContent);
            Assert.Contains("/home/knud/iglo", setup.TextContent);
            Assert.Contains("2026-01-08T09:14:00Z,99", setup.TextContent);
        });
    }

    [Fact]
    public async Task Group_scene_appears_once_on_each_participant_profile_and_links_to_the_others()
    {
        using var api = new CharacterQuizTestApi();
        using var context = await CreateAnonymousContext(api);
        var participants = new[] { "lupp", "bilbo", "raymond", "gitmejsen" };
        const string scene = "lupp-bilbo-raymond-gitmejsen-highscore";

        foreach (var slug in participants)
        {
            var profile = context.Render<CharacterDetail>(parameters => parameters.Add(page => page.Slug, slug));
            var card = Assert.Single(profile.FindAll($"#collaboration-{scene}"));
            var linkedProfiles = card.QuerySelectorAll("a[href^='/characters/']")
                .Select(link => link.GetAttribute("href"))
                .ToArray();
            Assert.Equal(participants.Where(participant => participant != slug)
                .Select(participant => $"/characters/{participant}#collaboration-{scene}"), linkedProfiles);
            Assert.Equal($"{scene}.png", card.QuerySelector("a[download]")!.GetAttribute("download"));
        }
    }

    [Fact]
    public async Task Shared_gallery_exercises_keep_the_task_and_hide_the_result_until_expanded()
    {
        using var api = new CharacterQuizTestApi();
        using var context = await CreateAnonymousContext(api);
        var page = context.Render<GalleryPage>();
        var scenes = CharacterCatalog.All.SelectMany(character => character.Collaborations)
            .DistinctBy(scene => scene.Id).Where(scene => scene.Exercise is not null).ToArray();

        Assert.NotEmpty(scenes);
        Assert.Equal(scenes.Length, page.FindAll(".character-collaboration-exercise").Count);
        foreach (var scene in scenes)
        {
            var exercise = scene.Exercise!;
            var block = page.Find($"#{scene.Anchor} .character-collaboration-exercise");
            Assert.Contains("Prøv selv", block.TextContent, StringComparison.Ordinal);
            Assert.Contains(exercise.Topic, block.TextContent, StringComparison.Ordinal);
            Assert.Contains(exercise.Task, block.TextContent, StringComparison.Ordinal);
            var details = Assert.Single(block.QuerySelectorAll("details.character-collaboration-answer"));
            Assert.Equal("Vis forventet resultat", details.QuerySelector("summary")!.TextContent.Trim());
            Assert.Contains(exercise.ExpectedResult, details.TextContent, StringComparison.Ordinal);
            Assert.False(details.HasAttribute("open"));
            var code = block.QuerySelector("pre.character-collaboration-command code");
            Assert.Equal(exercise.StarterCode?.Trim().ReplaceLineEndings("\n"),
                code?.TextContent.Trim().ReplaceLineEndings("\n"));
            var source = block.QuerySelector(".character-collaboration-source");
            Assert.Equal(exercise.TeachingSource?.Href, source?.GetAttribute("href"));
            Assert.Equal(exercise.TeachingSource?.Label, source?.TextContent.Trim());
        }
    }

    [Fact]
    public async Task Filtering_by_Raymond_and_resetting_restores_the_full_gallery()
    {
        using var api = new CharacterQuizTestApi();
        using var context = await CreateAnonymousContext(api);
        var page = context.Render<GalleryPage>();
        var allAnchors = CharacterCatalog.All.SelectMany(character => character.Collaborations)
            .DistinctBy(scene => scene.Id).Select(scene => scene.Anchor).Order(StringComparer.Ordinal).ToArray();
        var raymond = CharacterCatalog.Find("raymond")!;
        var raymondAnchors = raymond.Collaborations.Select(scene => scene.Anchor).Order(StringComparer.Ordinal).ToArray();

        page.Find("#collaboration-character").Change(raymond.Slug);

        Assert.NotEmpty(raymondAnchors);
        Assert.Equal(raymondAnchors, VisibleAnchors());
        Assert.StartsWith($"{raymondAnchors.Length} ", page.Find(".collaboration-toolbar [role='status']").TextContent.Trim());

        page.Find("#collaboration-character").Change("");

        Assert.Equal(allAnchors, VisibleAnchors());
        Assert.StartsWith($"{allAnchors.Length} ", page.Find(".collaboration-toolbar [role='status']").TextContent.Trim());

        string[] VisibleAnchors() => page.FindAll("figure[id^='collaboration-']")
            .Select(card => card.Id!).Order(StringComparer.Ordinal).ToArray();
    }

    [Fact]
    public async Task Character_overview_and_library_category_offer_the_public_gallery_link()
    {
        using var api = new CharacterQuizTestApi();
        using var context = await CreateAnonymousContext(api);
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/characters");
        var overview = context.Render<CharacterIndex>();
        Assert.NotEmpty(overview.FindAll($"a[href='{GalleryPath}']"));

        navigation.NavigateTo("/library?category=characters");
        var library = context.Render<LibraryPage>();
        Assert.NotEmpty(library.FindAll($"a[href='{GalleryPath}']"));
    }

    private static async Task<LearningUiTestContext> CreateAnonymousContext(CharacterQuizTestApi api)
    {
        var context = await LearningUiTestContext.CreateAsync(api,
            configure: services => services.AddSingleton<LearningContext>());
        await context.Auth.LogoutLocalAsync();
        return context;
    }
}
