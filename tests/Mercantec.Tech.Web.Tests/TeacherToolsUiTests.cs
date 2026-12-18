using System.Net;
using System.Net.Http.Json;
using System.Xml.Linq;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Notion;
using Mercantec.Tech.Web.Pages.Teacher;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class TeacherToolsUiTests
{
    [Fact]
    public async Task Searching_for_the_tour_moves_both_guides_into_the_results_without_duplicating_them()
    {
        using var api = new HoldApi();
        await using var context = await CreateContext(api, teacher: true);
        var page = context.Render<Tools>();
        var search = page.Find("input[type=search]");

        search.Input("rundvisning");
        Assert.Single(page.FindAll("#rundvisning"));
        Assert.Equal(2, page.FindAll("#tool-results #rundvisning button").Count);
        Assert.Empty(page.FindAll(".tools-empty"));

        search.Input("");
        Assert.Single(page.FindAll(".tools-sidebar #rundvisning"));
        Assert.Empty(page.FindAll("#tool-results #rundvisning"));
    }

    [Fact]
    public async Task Each_tool_has_a_distinct_icon_from_the_local_sprite()
    {
        using var api = new HoldApi();
        await using var context = await CreateContext(api, teacher: true);
        var page = context.Render<Tools>();

        var icons = page.FindAll(".tool-link")
            .Select(link => Assert.Single(link.QuerySelectorAll(".tool-icon use")).GetAttribute("href") ?? "")
            .ToArray();
        Assert.Equal(21, icons.Length);
        Assert.Distinct(icons);

        var sprite = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
            "web", "wwwroot", "images", "teacher-tools.svg"));
        var symbols = sprite.Descendants(XName.Get("symbol", "http://www.w3.org/2000/svg"))
            .Where(symbol => symbol.HasElements)
            .Select(symbol => $"/images/teacher-tools.svg#{symbol.Attribute("id")?.Value}").ToHashSet();
        Assert.All(icons, icon => Assert.Contains(icon, symbols));
    }

    [Fact]
    public async Task Search_matches_Danish_words_and_keywords_and_clearing_keeps_the_category()
    {
        using var api = new HoldApi();
        await using var context = await CreateContext(api, teacher: true);
        var page = context.Render<Tools>();

        page.FindAll(".tool-filters button").Single(b => b.TextContent.Trim() == "Undervisning").Click();
        Assert.Equal("undervisning", Assert.Single(page.FindAll("#tool-results section")).Id);
        page.Find("input[type=search]").Input("QUIZ  oevelser");
        Assert.Equal("/videnstjek?vis=administrer", Assert.Single(page.FindAll(".tool-link")).GetAttribute("href"));

        page.Find("button[aria-label='Ryd søgning']").Click();
        Assert.Equal("undervisning", Assert.Single(page.FindAll("#tool-results section")).Id);
        Assert.Equal(9, page.FindAll(".tool-link").Count);
    }

    [Fact]
    public async Task Resetting_empty_results_clears_search_and_category_but_preserves_the_selected_hold()
    {
        using var api = new HoldApi();
        await using var context = await CreateContext(api, teacher: true);
        var page = context.Render<Tools>();
        page.WaitForElement(".teacher-hold-picker select").Change(api.Second.ToString());
        page.Find(".mobile-filters select").Change("opsaetning");
        Assert.Equal("Opsætning", page.Find(".tool-filters [aria-pressed=true]").TextContent.Trim());
        Assert.Empty(page.FindAll(".teacher-hold-picker"));

        page.Find("input[type=search]").Input("kalender");
        Assert.Empty(page.FindAll("#tool-results section"));
        Assert.Equal("Ingen værktøjer fundet", page.Find(".tools-empty h2").TextContent);
        page.Find(".tools-empty button").Click();

        Assert.Empty(page.Find("input[type=search]").GetAttribute("value") ?? "");
        Assert.Equal("Alle værktøjer", page.Find(".tool-filters [aria-pressed=true]").TextContent.Trim());
        Assert.Equal(21, page.FindAll(".tool-link").Count);
        Assert.Single(page.FindAll($".teacher-hold-shortcuts a[href='/holds/{api.Second:D}?view=calendar']"));
        Assert.Equal(1, api.Requests);
    }

    [Fact]
    public async Task Searching_for_roulette_prompts_for_a_hold_then_links_to_its_matching_tool()
    {
        using var api = new HoldApi();
        await using var context = await CreateContext(api, teacher: true);
        var page = context.Render<Tools>();
        page.WaitForElement(".teacher-hold-picker select");
        page.Find("input[type=search]").Input("roulette");

        Assert.Contains("Grupperoulette", page.Find("#holdvaerktoejer").TextContent);
        Assert.Empty(page.FindAll(".teacher-hold-shortcuts, .tool-link"));
        page.Find(".teacher-hold-picker select").Change(api.First.ToString());
        var shortcut = Assert.Single(page.FindAll(".teacher-hold-shortcuts a"));
        Assert.Equal($"/holds/{api.First:D}/roulette?hold={api.First:D}", shortcut.GetAttribute("href"));
    }

    [Fact]
    public async Task Teacher_opens_scoped_tools_only_for_manageable_holds()
    {
        using var api = new HoldApi();
        await using var context = await CreateContext(api, teacher: true);
        var page = context.Render<Tools>();

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".teacher-hold-picker")));
        Assert.Contains(page.FindAll("a"), link => link.GetAttribute("href") == "/courses?import=lectio");
        Assert.Contains(page.FindAll("a"), link => link.GetAttribute("href") == "/teacher/eval");
        Assert.DoesNotContain(page.FindAll("option"), option => option.TextContent == "Læsning");
        Assert.Empty(page.FindAll(".teacher-hold-shortcuts"));

        page.Find(".teacher-hold-picker select").Change(api.Second.ToString());

        var shortcuts = page.FindAll(".teacher-hold-shortcuts a").Select(link => link.GetAttribute("href")).ToArray();
        Assert.Contains($"/holds/{api.Second:D}?view=submissions", shortcuts);
        Assert.Contains($"/holds/{api.Second:D}/roulette?hold={api.Second:D}", shortcuts);
        Assert.DoesNotContain(shortcuts, href => href?.Contains(api.First.ToString("D"), StringComparison.Ordinal) == true);

        context.ViewAs.Enter("elev", "Elev i forhåndsvisning");
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".teacher-hold-shortcuts")));
        Assert.Equal(1, api.Requests);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Teacher_tools_do_not_load_hold_data_in_student_view(bool teacher, bool preview)
    {
        using var api = new HoldApi();
        await using var context = await CreateContext(api, teacher, preview);
        var page = context.Render<Tools>();

        Assert.Contains("Denne side er for undervisere", page.Markup);
        Assert.Empty(page.FindAll(".teacher-tools-sections"));
        Assert.Equal(0, api.Requests);
    }

    private static Task<LearningUiTestContext> CreateContext(HoldApi api, bool teacher, bool preview = false) =>
        LearningUiTestContext.CreateAsync(api, teacher, preview,
            services => services.AddSingleton<NotionClient>());

    private sealed class HoldApi : HttpMessageHandler
    {
        public Guid First { get; } = Guid.NewGuid();
        public Guid Second { get; } = Guid.NewGuid();
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/api/notion/holds", request.RequestUri?.AbsolutePath);
            Requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new NotionHold[]
                {
                    new(First, "Første hold", true),
                    new(Second, "Andet hold", true),
                    new(Guid.NewGuid(), "Læsning", false)
                })
            });
        }
    }
}
