using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Pages;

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
