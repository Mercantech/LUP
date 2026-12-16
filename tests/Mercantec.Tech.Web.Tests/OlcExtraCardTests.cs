using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;
using Mercantec.Tech.Web.Pages.OLC;

namespace Mercantec.Tech.Web.Tests;

public sealed class OlcExtraCardTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);

    private static IRenderedComponent<OlcExtraCard> Render(BunitContext context, OlcPanel panel,
        OlcExtras? options = null, OlcDay? schedule = null) =>
        context.Render<OlcExtraCard>(p => p.Add(c => c.Panel, panel).Add(c => c.Box, new OlcBox(4, 8, 4, 4))
            .Add(c => c.Now, Now).Add(c => c.Extras, options ?? new OlcExtras()).Add(c => c.Schedule, schedule));

    [Fact]
    public async Task Next_uses_the_earliest_future_start_and_advances_to_later_days()
    {
        await using var context = new BunitContext();
        var day = new OlcDay(new(2026, 12, 16),
            [
                new("A", new("I gang", Now.AddMinutes(-20), Now.AddMinutes(5)), new("Eftermiddag", Now.AddHours(2), Now.AddHours(3))),
                new("B", null, null, Lessons: [new("Databaser", Now.AddMinutes(5), Now.AddHours(1))])
            ],
            [new("C", "Netværk", Now.AddDays(1), Now.AddDays(1).AddHours(1))]);
        var card = Render(context, OlcPanel.Next, schedule: day);

        Assert.Equal("Databaser", card.Find(".extra-title").TextContent);
        Assert.Equal("B", card.Find(".next-details b").TextContent);
        Assert.Equal("I dag kl. 09.05", card.Find("time").TextContent);
        Assert.Equal("Om 5 min. 00 sek.", card.Find(".countdown").TextContent);
        card.Render(p => p.Add(c => c.Now, Now.AddMinutes(5)));
        Assert.Equal("Eftermiddag", card.Find(".extra-title").TextContent);
        card.Render(p => p.Add(c => c.Now, Now.AddHours(2)));
        Assert.Equal("I morgen kl. 09.00", card.Find("time").TextContent);
        card.Render(p => p.Add(c => c.Now, Now.AddDays(1)));
        Assert.Equal("Ingen kommende aktiviteter", card.Find(".olc-empty").TextContent);
        card.Render(p => p.Add(c => c.Schedule, (OlcDay?)null));
        Assert.Contains("Henter holdplanen", card.Find(".olc-empty").TextContent);
    }

    [Fact]
    public async Task Timer_tracks_the_server_deadline_and_freezes_while_paused()
    {
        await using var context = new BunitContext();
        var options = new OlcExtras(ShowTimer: true, TimerTitle: "Workshop", TimerMinutes: 90);
        var card = Render(context, OlcPanel.Timer, options);
        Assert.Equal("1:30:00", card.Find("[role=timer]").TextContent);
        Assert.Equal("Klar", card.Find(".extra-label").TextContent);
        card.Render(p => p.Add(c => c.Extras, options with { PausedSeconds = 61 }));
        card.Render(p => p.Add(c => c.Now, Now.AddMinutes(5)));
        Assert.Equal("01:01", card.Find("[role=timer]").TextContent);
        Assert.Equal("På pause", card.Find(".extra-label").TextContent);
        var end = Now.AddMinutes(6);
        card.Render(p => p.Add(c => c.Extras, options with { TimerEnd = end }));
        Assert.Equal("01:00", card.Find("[role=timer]").TextContent);
        card.Render(p => p.Add(c => c.Now, end.AddMilliseconds(-200)));
        Assert.Equal("00:01", card.Find("[role=timer]").TextContent);
        card.Render(p => p.Add(c => c.Now, end.AddSeconds(1)));
        Assert.Equal("00:00", card.Find("[role=timer]").TextContent);
        Assert.Equal("Tiden er gået", card.Find(".extra-label").TextContent);
        Assert.Equal("5400", card.Find("progress").GetAttribute("value"));
    }

    [Fact]
    public async Task Qr_reuses_local_image_until_address_changes_and_ignores_invalid_urls()
    {
        await using var context = new BunitContext();
        var options = new OlcExtras(ShowQr: true);
        var card = Render(context, OlcPanel.Qr, options);
        var source = card.Find("img").GetAttribute("src");
        Assert.StartsWith("data:image/png;base64,", source);
        Assert.Contains("lup.dk", card.Find(".qr-label").TextContent);
        var renderer = card.FindComponent<ShareQr>();
        var renderCount = renderer.RenderCount;
        card.Render(p => p.Add(c => c.Now, Now.AddSeconds(1)));
        Assert.Equal(renderCount, renderer.RenderCount);
        card.Render(p => p.Add(c => c.Extras, options with { QrUrl = "https://lup.dk/library" }));
        Assert.NotEqual(source, card.Find("img").GetAttribute("src"));
        card.Render(p => p.Add(c => c.Extras, options with { QrUrl = "http://example.test/" }));
        Assert.Empty(card.FindAll("img"));
    }

    [Fact]
    public async Task Quote_card_escapes_text_and_tracks_selection_changes_without_reopening()
    {
        await using var context = new BunitContext();
        var card = Render(context, OlcPanel.Quote, new(ShowQuote: true));
        Assert.Equal("lup.dk/dagens-citat", card.Find(".quote-link").TextContent);
        var today = new DailyQuoteToday(new(2026, 12, 16), "Du kan <b>godt</b>!", "<img src=x>");
        card.Render(p => p.Add(c => c.Quote, today));
        Assert.Equal(today.Text, card.Find("blockquote").TextContent);
        Assert.Equal(today.Source, card.Find(".quote-source").TextContent);
        Assert.Empty(card.FindAll("img, b"));
        card.Render(p => p.Add(c => c.Quote, today with { Text = "Nyt valg", Source = null }));
        Assert.Equal("Nyt valg", card.Find("blockquote").TextContent);
        Assert.Empty(card.FindAll(".quote-source"));
        card.Render(p => p.Add(c => c.Quote, (DailyQuoteToday?)null));
        Assert.Empty(card.FindAll("blockquote"));
        Assert.Single(card.FindAll(".quote-link"));
    }

    [Theory]
    [InlineData(12, 23)]
    [InlineData(6, 22)]
    public async Task Only_show_the_quote_for_the_current_day_in_Denmark(int month, int utcHour)
    {
        await using var context = new BunitContext();
        var card = Render(context, OlcPanel.Quote, new(ShowQuote: true));
        var midnight = new DateTimeOffset(2026, month, 16, utcHour, 0, 0, TimeSpan.Zero);
        var quote = new DailyQuoteToday(new(2026, month, 16), "Dagens tekst", null);
        card.Render(p => p.Add(c => c.Now, midnight.AddSeconds(-1)).Add(c => c.Quote, quote));
        Assert.Equal(quote.Text, card.Find("blockquote").TextContent);
        card.Render(p => p.Add(c => c.Now, midnight));
        Assert.Empty(card.FindAll("blockquote"));
        card.Render(p => p.Add(c => c.Quote, quote with { Day = quote.Day.AddDays(2) }));
        Assert.Empty(card.FindAll("blockquote"));
    }

    [Fact]
    public async Task Code_tips_change_on_the_minute()
    {
        await using var context = new BunitContext();
        var card = Render(context, OlcPanel.Tip);
        var code = card.Find("code").TextContent;
        card.Render(p => p.Add(c => c.Now, Now.AddSeconds(59)));
        Assert.Equal(code, card.Find("code").TextContent);
        card.Render(p => p.Add(c => c.Now, Now.AddMinutes(1)));
        Assert.NotEqual(code, card.Find("code").TextContent);
    }
}
