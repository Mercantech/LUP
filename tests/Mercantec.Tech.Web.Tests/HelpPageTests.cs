using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using HelpPage = Mercantec.Tech.Web.Pages.Help;

namespace Mercantec.Tech.Web.Tests;

public sealed class HelpPageTests
{
    [Fact]
    public async Task Student_can_switch_topics_and_open_one_answer_at_a_time()
    {
        await using var context = await Setup();
        var page = context.Render<HelpPage>();
        Assert.Contains("Start rundvisningen", page.Find("[data-onboarding=help]").TextContent);
        Assert.Empty(page.FindAll(".help-roles, a[href^='/teacher']"));
        Assert.Single(page.FindAll("a[href='/info#qa']"));

        page.FindAll(".help-menu button").Single(b => b.TextContent.Trim() == "Hold og opgaver").Click();
        Assert.Equal("Hold og opgaver", page.Find("#help-title").TextContent);
        page.Find("#question-feedback").Click();
        Assert.Equal("question-feedback", Assert.Single(page.FindAll("[aria-expanded=true]")).Id);
        Assert.Equal("/afleveringer", page.Find("#answer-feedback a").GetAttribute("href"));
        Assert.Contains("Aflevér igen", page.Find("#answer-feedback").TextContent);
        page.Find("#question-feedback").Click();
        Assert.True(page.Find("#answer-feedback").HasAttribute("hidden"));
        Assert.Empty(page.FindAll(".help-actions"));

        page.Find(".help-picker select").Change("Noter og logbog");
        Assert.Equal("Noter og logbog", page.Find(".help-menu [aria-pressed=true]").TextContent.Trim());
        page.Find("#question-deling").Click();
        Assert.Contains("Alle undervisere", page.Find("#answer-deling").TextContent);
        Assert.Equal("/notebook", page.Find("#answer-deling a").GetAttribute("href"));
    }

    [Fact]
    public async Task Search_matches_Danish_across_topics_and_clearing_restores_the_selected_topic()
    {
        await using var context = await Setup();
        var page = context.Render<HelpPage>();
        page.Find(".help-picker select").Change("Hold og opgaver");
        page.Find("input[type=search]").Input("Hvor er mit digitale STUDIEKORT?");
        Assert.Equal("question-studiekort", Assert.Single(page.FindAll(".help-question")).Id);
        Assert.Equal("/info#studiekort", page.Find(".help-actions a").GetAttribute("href"));

        page.Find("input[type=search]").Input("FREMMOEDE fravaer");
        Assert.Equal("question-fremmoede", Assert.Single(page.FindAll(".help-question")).Id);
        page.Find("input[type=search]").Input("fravær xyz123");
        Assert.Empty(page.FindAll(".help-question"));
        page.Find(".help-empty button").Click();
        Assert.Equal("Hold og opgaver", page.Find("#help-title").TextContent);
        page.Find("input[type=search]").Input("feedback");
        page.Find("input[type=search]").KeyDown("Escape");
        Assert.Empty(page.Find("input[type=search]").GetAttribute("value") ?? "");
        Assert.Equal("Hold og opgaver", page.Find("#help-title").TextContent);
    }

    [Fact]
    public async Task Changing_audience_keeps_the_search_and_prioritizes_the_matching_task()
    {
        await using var context = await Setup(teacher: true);
        var page = context.Render<HelpPage>();
        page.Find("input[type=search]").Input("aflevering");
        Assert.Equal("question-vurdering", page.Find(".help-question").Id);
        page.FindAll(".help-roles button").Single(b => b.TextContent == "Elev").Click();
        Assert.Equal("aflevering", page.Find("input[type=search]").GetAttribute("value"));
        Assert.Equal("question-aflevering", page.Find(".help-question").Id);
        page.Find("input[type=search]").Input("Jeg kan ikke finde mit hold");
        Assert.Equal("question-mit-hold", page.Find(".help-question").Id);
    }

    [Fact]
    public async Task Teacher_can_share_the_student_Lectio_instructions_without_switching_accounts()
    {
        await using var teacher = await Setup(teacher: true);
        var page = teacher.Render<HelpPage>();
        page.Find("#question-lectio").Click();
        Assert.Contains("Kobl Auth", page.Find("#answer-lectio").TextContent);
        Assert.Equal("/lectio", page.Find(".help-actions a").GetAttribute("href"));
        page.Find(".help-actions button").Click();
        var clipboard = (Clipboard)teacher.Services.GetRequiredService<IJSRuntime>();
        Assert.EndsWith("/help?guide=lectio", clipboard.Link);

        page.FindAll(".help-roles button").Single(b => b.TextContent == "Elev").Click();
        page.Find("#question-lectio").Click();
        Assert.False(teacher.ViewAs.IsActive);
        Assert.Empty(page.FindAll(".help-actions a"));
        Assert.Contains("Kobl min profil", page.Find("#answer-lectio").TextContent);
        Assert.Contains("Kopiér link til eleven", page.Find(".help-actions button").TextContent);
        page.Find(".help-actions button").Click();
        Assert.Contains("Link kopieret", page.Find(".help-actions").TextContent);
        Assert.EndsWith("/help?guide=lectio&vis=elev", clipboard.Link);

        await using var pupil = await Setup();
        pupil.Services.GetRequiredService<NavigationManager>().NavigateTo(clipboard.Link!);
        var studentPage = pupil.Render<HelpPage>();
        Assert.Equal("/lectio", studentPage.Find("#answer-lectio a").GetAttribute("href"));
        Assert.Contains("Tjek igen", studentPage.Find("#answer-lectio").TextContent);
        foreach (var internalText in new[] { "Kobl Auth", "Collector", "lc.mags.dk" })
            Assert.DoesNotContain(internalText, studentPage.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Shared_student_answer_opens_in_the_right_topic_and_can_be_copied_manually()
    {
        await using var context = await Setup(teacher: true);
        var nav = context.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/help?guide=feedback&vis=elev");
        var page = context.Render<HelpPage>();
        Assert.Equal("Elev", page.Find(".help-roles [aria-pressed=true]").TextContent);
        Assert.Equal("Hold og opgaver", page.Find("#help-title").TextContent);
        Assert.Equal("question-feedback", page.Find(".help-question").Id);
        Assert.Equal("true", page.Find("#question-feedback").GetAttribute("aria-expanded"));
        Assert.Empty(page.FindAll(".help-actions a"));
        ((Clipboard)context.Services.GetRequiredService<IJSRuntime>()).Blocked = true;
        page.Find(".help-actions button").Click();
        Assert.Equal(nav.Uri, page.Find(".help-copy input[readonly]").GetAttribute("value"));
        page.FindAll(".help-roles button").Single(b => b.TextContent == "Underviser").Click();
        Assert.Empty(page.FindAll(".help-copy, .help-student-preview"));
        Assert.Single(page.FindAll("#question-nyt-hold"));
    }

    [Theory]
    [InlineData(false, "/help?guide=vaerktoejer&vis=underviser")]
    [InlineData(true, "/help?guide=vaerktoejer")]
    [InlineData(true, "/help?guide=aflevering&vis=elev")]
    public async Task Restricted_guides_remain_unavailable_by_link_and_search(bool preview, string path)
    {
        await using var context = await Setup(teacher: preview, preview: preview);
        context.Services.GetRequiredService<NavigationManager>().NavigateTo(path);
        var page = context.Render<HelpPage>();
        Assert.Contains("delte svar", page.Find(".help-message").TextContent);
        Assert.Empty(page.FindAll(".help-roles, #question-vaerktoejer, a[href^='/teacher']"));
        if (preview)
        {
            Assert.Empty(page.FindAll(".help-tour, #question-aflevering"));
            Assert.Single(page.FindAll("#question-afslut"));
        }
        page.Find("input[type=search]").Input("underviserværktøjer");
        Assert.Empty(page.FindAll(".help-question, .help-message"));
        if (preview)
        {
            await page.InvokeAsync(context.ViewAs.Exit);
            Assert.Single(page.FindAll(".help-roles"));
            Assert.Single(page.FindAll(".help-tour"));
        }
    }

    private static Task<LearningUiTestContext> Setup(bool teacher = false, bool preview = false) =>
        LearningUiTestContext.CreateAsync(new NoRequests(), teacher, preview, services =>
        {
            var runtime = (IJSRuntime)services.Last(s => s.ServiceType == typeof(IJSRuntime)).ImplementationInstance!;
            services.AddSingleton<IJSRuntime>(new Clipboard(runtime));
        });

    private sealed class NoRequests : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new InvalidOperationException("Help must not request account or course data.");
    }

    private sealed class Clipboard(IJSRuntime browser) : IJSRuntime
    {
        public string? Link { get; private set; }
        public bool Blocked { get; set; }

        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) =>
            InvokeAsync<T>(identifier, CancellationToken.None, args);

        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken ct, object?[]? args)
        {
            if (identifier != "navigator.clipboard.writeText") return browser.InvokeAsync<T>(identifier, ct, args);
            if (Blocked) throw new JSException("Clipboard blocked");
            Link = (string)args![0]!;
            return ValueTask.FromResult(default(T)!);
        }
    }
}
