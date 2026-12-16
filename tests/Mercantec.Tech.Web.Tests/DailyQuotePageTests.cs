using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class DailyQuotePageTests
{
    private static readonly DateOnly Today = new(2026, 12, 16);
    private static readonly DailyQuoteEntry Proposal = new(Guid.NewGuid(), "Bliv ved.", "Kodeklubben",
        DateTimeOffset.UtcNow, null, false, false, "Afsender");
    private static readonly DailyQuoteEntry Selected = Proposal with { Id = Guid.NewGuid(), Text = "Dagens tekst", Day = Today };

    [Fact]
    public async Task StudentCanSubmitAndWithdrawButCannotChooseOrReadOthers()
    {
        using var api = new QuoteApi(false);
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<DailyQuotes>();
        page.WaitForElement(".composer");
        Assert.Empty(page.FindAll(".choose, .proposal, .quote-heading a"));
        Assert.Contains("Dagens tekst", page.Find("blockquote").TextContent);
        Assert.DoesNotContain("Afsender", page.Markup);
        page.Find("#quote-text").Input("  Første\n  skridt ");
        page.Find("#quote-source").Input("  En bog  ");
        page.Find(".composer").Submit();
        page.WaitForElement(".proposal");
        Assert.Equal(new DailyQuoteInput("Første skridt", "En bog"), api.LastInput);
        Assert.Contains("Afventer svar", page.Find(".proposal").TextContent);
        page.Find(".proposal button").Click();
        Assert.Null(api.Deleted);
        page.Find(".confirm").Click();
        page.WaitForElement(".empty");
        Assert.Equal(Proposal.Id, api.Deleted);
    }

    [Fact]
    public async Task ReplacementConfirmsTheActualSelectionAndKeepsUnsentDraft()
    {
        using var api = new QuoteApi(true);
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<DailyQuotes>();
        page.WaitForElement(".choose");
        page.Find("#quote-text").Input("Gem min kladde");
        page.Find(".choose").Click();
        Assert.Contains("Dagens tekst", page.Find(".decision").TextContent);
        Assert.Null(api.Selection);
        page.Find(".confirm").Click();
        page.WaitForAssertion(() => Assert.Contains(Proposal.Text, page.Find("blockquote").TextContent));
        Assert.Equal(new DailyQuoteSelection(Today, Selected.Id), api.Selection);
        Assert.Equal("Gem min kladde", page.Find("#quote-text").GetAttribute("value") ?? page.Find("#quote-text").TextContent);
    }

    [Fact]
    public async Task ConflictRefreshesQueueWithoutSubmittingAgain()
    {
        using var api = new QuoteApi(true) { Conflict = true };
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<DailyQuotes>();
        page.WaitForElement(".choose").Click();
        page.Find(".confirm").Click();
        page.WaitForAssertion(() => Assert.Contains("Listen er opdateret", page.Find("[role=alert]").TextContent));
        Assert.Empty(page.FindAll(".choose, .decision"));
        Assert.Equal(1, api.Choices);
    }

    [Fact]
    public async Task StudentPreviewHidesTeacherQueueAndMutations()
    {
        using var api = new QuoteApi(true);
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true, preview: true);
        var page = context.Render<DailyQuotes>();
        page.WaitForElement("blockquote");
        Assert.DoesNotContain("Afsender", page.Markup);
        Assert.Empty(page.FindAll(".queue, .composer, .quote-heading a"));
    }

    [Fact]
    public async Task ApprovalRequiresConfirmationAndMovesPendingProposalToPool()
    {
        using var api = new PoolApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<DailyQuotes>();
        page.WaitForElement(".approve").Click();
        Assert.Contains("automatisk", page.Find(".decision").TextContent);
        Assert.Empty(api.Changes);
        page.Find(".confirm").Click();
        page.WaitForElement(".empty");
        Assert.Equal((Proposal.Id, true), Assert.Single(api.Changes));
        Assert.Contains("godkendt til puljen", page.Find("[role=status]").TextContent);
    }

    [Fact]
    public async Task TeacherCanSearchReadTheOriginalPauseAndResumeTodaysPoolQuote()
    {
        using var api = new PoolApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("/dagens-citat?vis=pulje");
        var page = context.Render<DailyQuotes>();
        page.WaitForElement(".pool-toggle");
        Assert.Contains("Automatisk", page.Find(".origin").TextContent);
        Assert.Equal(PoolItem.ReferenceUrl, page.Find(".today a.reference").GetAttribute("href"));
        Assert.Equal(PoolItem.ReferenceUrl, page.Find(".proposal a.reference").GetAttribute("href"));
        Assert.Contains("Valgt automatisk", page.Find(".pool-state").TextContent);
        page.Find("input[type=search]").Input("Et andet navn");
        Assert.Empty(page.FindAll(".proposal"));
        page.Find("input[type=search]").Input("kodeklub");
        page.Find(".pool-toggle").Click();
        Assert.Contains("Dagens citat", page.Find(".decision").TextContent);
        page.Find(".confirm").Click();
        page.WaitForAssertion(() => Assert.Contains("På pause", page.Find(".pool-state").TextContent));
        Assert.Equal((PoolItem.Id, false), Assert.Single(api.Changes));
        Assert.Empty(page.FindAll(".choose, blockquote"));
        page.Find(".pool-toggle").Click();
        page.Find(".confirm").Click();
        page.WaitForElement(".choose");
        Assert.Equal((PoolItem.Id, true), api.Changes.Last());
        Assert.Contains(PoolItem.Text, page.Find("blockquote").TextContent);
    }

    [Fact]
    public async Task AutomaticDisplayDoesNotOccupyTheManualDate()
    {
        using var api = new PoolApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<DailyQuotes>();
        page.WaitForElement(".choose").Click();
        Assert.Contains("automatiske", page.Find(".decision").TextContent);
        page.Find(".confirm").Click();
        page.WaitForAssertion(() => Assert.Contains("Valgt af en underviser", page.Find(".origin").TextContent));
        Assert.Equal(new DailyQuoteSelection(Today, null), api.Selection);
        Assert.Contains(Proposal.Text, page.Find("blockquote").TextContent);
    }

    [Fact]
    public async Task StudentSeesOwnApprovalWithoutPoolControlsOrWithdrawal()
    {
        using var api = new PoolApi(teacher: false);
        await using var context = await LearningUiTestContext.CreateAsync(api);
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("/dagens-citat?vis=pulje");
        var page = context.Render<DailyQuotes>();
        Assert.Contains("Aktiv i puljen", page.WaitForElement(".pool-state").TextContent);
        Assert.Empty(page.FindAll(".queue button:not(.refresh), .queue nav, .pool"));
    }

    private static readonly DailyQuoteEntry PoolItem = Proposal with
    {
        Id = Guid.NewGuid(), Text = "Lær lidt hver dag.", SubmittedBy = null,
        InPool = true, ReferenceUrl = "https://example.test/original"
    };

    private sealed class PoolApi(bool teacher = true) : HttpMessageHandler
    {
        public List<(Guid Id, bool Active)> Changes { get; } = [];
        public DailyQuoteSelection? Selection { get; private set; }
        private DailyQuoteEntry pool = PoolItem;
        private DailyQuoteEntry entry = teacher ? Proposal : Proposal with { InPool = true, Mine = true };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            const string root = "/api/daily-quotes";
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Put && path.EndsWith("/pool", StringComparison.Ordinal))
            {
                var active = (await request.Content!.ReadFromJsonAsync<DailyQuoteApproval>(ct))!.InPool;
                var id = Guid.Parse(request.RequestUri.Segments[^2].TrimEnd('/'));
                Changes.Add((id, active));
                if (id == pool.Id) pool = pool with { InPool = active };
                else entry = entry with { InPool = active };
            }
            else if (request.Method == HttpMethod.Put)
            {
                Assert.Equal($"{root}/{Proposal.Id}/select", path);
                Selection = await request.Content!.ReadFromJsonAsync<DailyQuoteSelection>(ct);
                entry = entry with { Day = Selection!.Day };
            }
            else Assert.Equal(root, path);

            var automatic = entry.Day is null && pool.InPool == true;
            var chosen = automatic ? pool : entry.Day == Today ? entry : null;
            var board = new DailyQuoteBoard(Today, teacher,
                chosen is null ? null : new(Today, chosen.Text, chosen.Source), teacher ? [pool, entry] : [entry],
                automatic, automatic && teacher ? pool.Id : null, chosen?.ReferenceUrl);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(board) };
        }
    }

    private sealed class QuoteApi(bool teacher) : HttpMessageHandler
    {
        public DailyQuoteInput? LastInput { get; private set; }
        public Guid? Deleted { get; private set; }
        public DailyQuoteSelection? Selection { get; private set; }
        public int Choices { get; private set; }
        public bool Conflict { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            const string root = "/api/daily-quotes";
            if (request.Method == HttpMethod.Post)
            {
                Assert.Equal(root, path);
                LastInput = await request.Content!.ReadFromJsonAsync<DailyQuoteInput>(ct);
            }
            else if (request.Method == HttpMethod.Put)
            {
                Assert.Equal($"{root}/{Proposal.Id}/select", path);
                Choices++;
                Selection = await request.Content!.ReadFromJsonAsync<DailyQuoteSelection>(ct);
                if (Conflict)
                    return new(HttpStatusCode.Conflict) { Content = JsonContent.Create(new { error = "Optaget" }) };
            }
            else if (request.Method == HttpMethod.Delete)
            {
                Assert.Equal($"{root}/{Proposal.Id}", path);
                Deleted = Proposal.Id;
            }
            else Assert.Equal(root, path);

            var selected = Selection is null ? Selected : Proposal with { Day = Today };
            DailyQuoteEntry[] entries = teacher
                ? Selection is null ? [Selected, Proposal] : [selected]
                : LastInput is null || Deleted.HasValue ? [] : [Proposal with { Mine = true, Text = LastInput.Text }];
            var board = new DailyQuoteBoard(Today, teacher, new(Today, selected.Text, selected.Source), entries);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(board) };
        }
    }
}
