using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.Public;

namespace Mercantec.Tech.Web.Tests;

public sealed class PublicContentTests
{
    [Theory]
    [InlineData("")]
    [InlineData("/")]
    [InlineData("/oplev")]
    [InlineData("/oplev#historier")]
    [InlineData("/flyveruten")]
    [InlineData("/flyveruten#machine-learning")]
    [InlineData("/uden-panik")]
    [InlineData("/uden-panik#oevelser")]
    [InlineData("/search?q=Arduino")]
    [InlineData("/library")]
    [InlineData("/mcp-guide#opsaetning")]
    [InlineData("/info#studiekort")]
    [InlineData("/OLC/Dashboard")]
    [InlineData("/olc/dashboard/?screen=1")]
    [InlineData("/Datahouse/house")]
    [InlineData("/datahouse/house?etage=1&rum=A1.39")]
    [InlineData("/courses/template/h2#theory")]
    [InlineData("/subjects/iot/mqtt")]
    [InlineData("/explore/modules")]
    [InlineData("/projects")]
    [InlineData("/projects/?q=web#gallery")]
    [InlineData("/explore/projects")]
    [InlineData("/explore/projects/sensorstation")]
    [InlineData("/badges/hawaii")]
    [InlineData("/characters")]
    [InlineData("/characters/lupp")]
    [InlineData("/characters/vatson?from=library")]
    [InlineData("/characters/raymond#appearances")]
    [InlineData("/characters/beaver")]
    [InlineData("/characters/fox")]
    public void PublicReadingRoutesDoNotRequireLogin(string path) => Assert.True(PublicPageAccess.Allows(path));

    [Theory]
    [InlineData("/student")]
    [InlineData("/oplev/private")]
    [InlineData("/flyveruten/private")]
    [InlineData("/uden-panik/private")]
    [InlineData("/universe")]
    [InlineData("/settings")]
    [InlineData("/teacher/tools")]
    [InlineData("/teacher/eval")]
    [InlineData("/teacher/eval/evaluations/demo/results?public=true")]
    [InlineData("/teacher")]
    [InlineData("/teacher/view-as/123?published=true")]
    [InlineData("/profile")]
    [InlineData("/dagens-citat")]
    [InlineData("/rights")]
    [InlineData("/lectio")]
    [InlineData("/notion/30000000-0000-0000-0000-000000000001?published=true")]
    [InlineData("/courses/30000000-0000-0000-0000-000000000001")]
    [InlineData("/projects/mine")]
    [InlineData("/projects/group/30000000-0000-0000-0000-000000000001/git?public=true")]
    [InlineData("/projects/game-design")]
    [InlineData("/projects/private")]
    [InlineData("/progress/badges")]
    [InlineData("/calendar")]
    [InlineData("/learning/h3/days/2026-11-06")]
    [InlineData("/quests/30000000-0000-0000-0000-000000000001/submit")]
    [InlineData("/universe/shop")]
    [InlineData("/notifications")]
    [InlineData("/gifts")]
    [InlineData("/gifts/30000000-0000-0000-0000-000000000001")]
    [InlineData("/polls/30000000-0000-0000-0000-000000000001")]
    [InlineData("/courses/template-private/123")]
    [InlineData("/characters/lupp/private")]
    public void PrivateRoutesRemainProtectedEvenWithPublicLookingQueries(string path) => Assert.False(PublicPageAccess.Allows(path));

    [Fact]
    public void FlightVisitsEveryPublishedPlanOnceAndEndsWithTheExam()
    {
        var stops = FlightStop.All;
        Assert.Equal(Web.Courses.CourseTemplateCatalog.All.Select(plan => plan.Slug).Order(),
            stops.Select(stop => stop.Slug).Order());
        Assert.All(stops, stop => Assert.True(PublicPageAccess.Allows(stop.Plan.Path)));
        Assert.Equal("h6", stops[^1].Slug);
        Assert.Equal(new[] { "iben", "bilbo", "bat", "karla", "knud", "whale", "lupp", "chameleon", "gummianden" },
            stops.Select(stop => stop.Guide.Slug));
        Assert.All(stops, stop =>
        {
            Assert.NotNull(stop.Guide.DisplayPortrait);
            Assert.True(PublicPageAccess.Allows(stop.Guide.Path));
        });
    }

    [Theory]
    [InlineData("praktisk information")]
    [InlineData("Canva for Education")]
    [InlineData("Datahouse parkering")]
    [InlineData("studiekort")]
    [InlineData("fravær")]
    public void PracticalInformationIsDiscoverable(string query)
    {
        Assert.Single(PublicGlobalSearch.Search(query), hit => hit.Href == "/info");
    }


    [Fact]
    public void Daily_quote_is_searchable_only_in_the_member_catalog()
    {
        var page = Assert.Single(PublicGlobalSearch.MemberPages(), hit => hit.Href == "/dagens-citat");
        Assert.True(PublicGlobalSearch.Matches(page, "motiverende besked"));
        Assert.DoesNotContain(PublicGlobalSearch.Search("Dagens citat"), hit => hit.Href == page.Href);
    }

    [Fact]
    public void Public_search_links_to_the_catalog_and_keeps_personal_projects_separate()
    {
        var hits = PublicGlobalSearch.Search("Projekter").ToArray();
        Assert.Equal("Projekter", Assert.Single(hits, hit => hit.Href == "/projects").Title);
        Assert.DoesNotContain(hits, hit => hit.Href == "/projects/mine");
        Assert.Contains(PublicGlobalSearch.MemberPages(), hit => hit.Href == "/projects/mine");
    }

    [Fact]
    public void EveryPublicSearchResultOpensAnAllowedRoute()
    {
        var results = new[] { "H", "API", "Arduino", "Game", "badge", "DEMO", "Git" }.SelectMany(PublicCatalog.Search).ToArray();
        Assert.NotEmpty(results);
        Assert.All(results, h => Assert.True(PublicPageAccess.Allows(h.Href), h.Href));
        Assert.DoesNotContain(results, h => h.Kind == "Quest");
        Assert.Empty(PublicCatalog.Search("Alex Jensen"));
        Assert.Empty(PublicCatalog.Search("Maja Holm"));
    }

    [Theory]
    [InlineData("LUPP", "/characters/lupp")]
    [InlineData("Vatson", "/characters/vatson")]
    [InlineData("VATEK", "/characters/vatson")]
    [InlineData("Raymond", "/characters/raymond")]
    [InlineData("Bæver", "/characters/beaver")]
    [InlineData("Ræv", "/characters/fox")]
    [InlineData("Blå team", "/characters/beaver")]
    [InlineData("Rød team", "/characters/fox")]
    [InlineData("Sikkerhed og test", "/characters/beaver")]
    [InlineData("Sikkerhed og test", "/characters/fox")]
    [InlineData("Game Design", "/characters/lupp")]
    public void CharacterSearchFindsThePublicProfile(string query, string path)
    {
        var hit = Assert.Single(PublicCatalog.Search(query), hit => hit.Href == path);
        Assert.Equal("Karakter", hit.Kind);
        Assert.True(PublicPageAccess.Allows(hit.Href));
    }

    [Fact]
    public void ProjectCatalogContainsOnlyExplicitDemoPresentationsAndNoClassVisibilityMapping()
    {
        Assert.Equal(3, PublicCatalog.Projects.Count);
        Assert.All(PublicCatalog.Projects, project => Assert.True(project.IsDemo));
        Assert.Null(PublicCatalog.FindProject("iot")); // Existing private project must not become public.
        Assert.Null(PublicCatalog.FindProject("rune")); // Shared with a class is not public consent.
    }

    [Fact]
    public void PublicBadgeContractDoesNotContainPersonalAwardFields()
    {
        Assert.NotEmpty(PublicCatalog.Badges);
        var names = typeof(Mercantec.Tech.Contracts.BadgeDefinition).GetProperties().Select(p => p.Name).ToArray();
        Assert.DoesNotContain("Rank", names);
        Assert.DoesNotContain("Owner", names);
        Assert.DoesNotContain("UserSub", names);
        Assert.DoesNotContain("AwardedAt", names);
    }
}
