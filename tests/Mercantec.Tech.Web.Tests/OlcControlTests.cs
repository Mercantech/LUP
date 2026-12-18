using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Pages.OLC;

namespace Mercantec.Tech.Web.Tests;

public sealed class OlcControlTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Student_and_student_preview_do_not_request_settings(bool teacher, bool preview)
    {
        using var api = new ScreenApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher, preview);
        var page = context.Render<Styring>();

        Assert.Empty(page.FindAll("#olc-message"));
        Assert.Equal(0, api.Requests);
    }

    [Fact]
    public async Task Preview_is_local_until_save_and_cannot_create_a_blank_screen()
    {
        using var api = new ScreenApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<Styring>();
        page.WaitForElement("#olc-message");
        page.Find("#olc-theme-choices [aria-label='Jul']").Click();
        page.Find("#olc-message").Input("Fælles opstart");
        page.Find("#olc-duration").Change("15");
        page.Find("#olc-show-schedule").Change(false);
        page.Find("#olc-show-teachers").Change(false);
        page.Find("#olc-show-deployments").Change(false);

        Assert.True(page.Find(".control-actions .action").HasAttribute("disabled"));
        Assert.Equal("christmas", page.Find(".olc-preview").GetAttribute("data-palette"));
        Assert.Equal("Fælles opstart", page.Find(".designer-tile .message-text").TextContent);
        Assert.Empty(api.Writes);

        page.Find("#olc-show-schedule").Change(true);
        page.Find("#olc-seconds").Change("30");
        page.Find(".control-actions .action").Click();
        page.WaitForAssertion(() => Assert.Contains("gemt", page.Find(".control-status").TextContent));
        var settings = Assert.Single(api.Writes);
        Assert.Equal("christmas", settings.Theme);
        Assert.False(settings.ShowDeployments);
        Assert.False(settings.ShowTeachers);
        Assert.Equal(30, settings.PageSeconds);
        Assert.InRange(settings.MessageUntil!.Value, DateTimeOffset.UtcNow.AddMinutes(14), DateTimeOffset.UtcNow.AddMinutes(16));
    }

    [Fact]
    public async Task Message_previews_unicode_and_catalog_images_before_publishing_and_can_be_cleared()
    {
        using var api = new ScreenApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<Styring>();
        page.WaitForElement(".message-editor button[aria-label='Indsæt emoji']");
        const string message = "Hej 👋 :vatson: og :ukendt:";
        page.Find("#olc-message").Input(message);
        foreach (var preview in new[] { ".message-sample", ".designer-tile[data-panel=Message]" })
        {
            var image = page.WaitForElement(preview + " img.custom-emoji");
            Assert.Equal("Vatson vinker", image.GetAttribute("alt"));
            Assert.Equal("Hej 👋  og :ukendt:", page.Find(preview + " .emoji-text").TextContent);
        }
        Assert.Empty(api.Writes);
        page.Find(".control-actions .action").Click();
        page.WaitForAssertion(() => Assert.Equal(message, Assert.Single(api.Writes).Message));
        page.Find(".message-settings .text-button").Click();
        Assert.Empty(page.FindAll(".message-sample, .designer-tile[data-panel=Message]"));
        Assert.True(page.Find("#olc-duration").HasAttribute("disabled"));
        page.Find(".control-actions .action").Click();
        page.WaitForAssertion(() => Assert.Null(api.Writes.Last().Message));
    }

    [Fact]
    public async Task Message_can_be_resized_moved_scaled_and_published_alone_without_an_expiry()
    {
        using var api = new ScreenApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<Styring>();
        page.WaitForElement("#olc-message").Input("Pause 👋");
        foreach (var id in new[] { "schedule", "teachers", "deployments" })
            page.Find("#olc-show-" + id).Change(false);
        Assert.True(page.Find(".control-actions .action").HasAttribute("disabled"));
        page.Find("#olc-duration").Change("0");
        page.Find(".dimensions select[aria-label=Bredde]").Change("8");
        page.Find(".dimensions select[aria-label=Højde]").Change("2");
        page.Find(".designer-tile[data-panel=Message] .move").KeyDown("ArrowDown");
        page.Find("#olc-message-scale").Input("75");
        Assert.Equal("75", page.Find(".message-space").GetAttribute("data-scale"));
        Assert.Empty(api.Writes);
        page.Find(".control-actions .action").Click();
        page.WaitForAssertion(() => Assert.Single(api.Writes));
        var saved = api.Writes.Single();
        Assert.Equal(new OlcBox(0, 1, 8, 2), saved.Layout!.Message);
        Assert.Equal(75, saved.Extras!.MessageScale);
        Assert.Null(saved.MessageUntil);
    }

    [Fact]
    public async Task Design_changes_are_local_and_one_save_publishes_all_component_options()
    {
        using var api = new ScreenApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<Styring>();
        page.WaitForElement(".designer-tile");
        page.Find("#olc-deployment-count").Change("9");
        page.Find("#olc-schedule-count").Change("2");
        page.Find("#olc-show-commits").Change(false);
        page.FindAll(".preset").Single(b => b.TextContent.Contains("Dokploy i fokus")).Click();
        Assert.Equal(9, page.FindAll(".sample-deployments .sample-row").Count);
        Assert.Empty(page.FindAll(".sample-deployments small"));
        Assert.Empty(api.Writes);
        page.Find(".control-actions .action").Click();
        page.WaitForAssertion(() => Assert.Contains("gemt", page.Find(".control-status").TextContent));
        var saved = Assert.Single(api.Writes);
        Assert.Equal(9, saved.DeploymentCount);
        Assert.Equal(2, saved.ScheduleCount);
        Assert.False(saved.ShowCommitMessages);
        Assert.Equal(new OlcBox(4, 0, 8, 12), saved.Layout!.Deployments);
        Assert.True(saved.Layout.IsValid(saved));
    }

    [Fact]
    public async Task Layout_can_be_edited_by_keyboard_and_undone_without_changing_the_published_screen()
    {
        using var api = new ScreenApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<Styring>();
        const string schedule = ".designer-tile[data-panel=Schedule]";
        page.WaitForElement(schedule);
        page.Find(schedule + " .resize").KeyDown("ArrowRight");
        Assert.Contains("--w:8", page.Find(schedule).GetAttribute("style"));
        page.Find(".dimensions select[aria-label=Højde]").Change("8");
        Assert.Contains("--h:8", page.Find(schedule).GetAttribute("style"));
        page.FindAll(".control-actions .text-button").Single(b => b.TextContent == "Fortryd").Click();
        Assert.Equal(new OlcBox(0, 0, 7, 12).GridStyle(), page.Find(schedule).GetAttribute("style"));
        Assert.Empty(api.Writes);
    }

    [Fact]
    public async Task Extra_cards_are_opt_in_and_the_timer_only_starts_on_publish()
    {
        using var api = new ScreenApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<Styring>();
        page.WaitForElement("#olc-show-next");
        Assert.Equal(3, page.FindAll(".designer-tile").Count);
        Assert.Equal("_blank", page.Find(".extra-picker a[href='/dagens-citat']").GetAttribute("target"));
        foreach (var id in new[] { "next", "timer", "qr", "tip", "quote" })
            page.Find("#olc-show-" + id).Change(true);
        Assert.Equal(8, page.FindAll(".designer-tile").Count);
        Assert.Contains("Eksempel", page.Find(".designer-tile[data-panel='Quote'] .sample-quote").TextContent);
        page.Find("#olc-timer-title").Input("Parprogrammering");
        page.Find("#olc-timer-minutes").Input("15");
        page.Find("#olc-qr-url").Input("http://example.test");
        Assert.True(page.Find(".control-actions .action").HasAttribute("disabled"));
        Assert.Empty(page.FindAll(".sample-qr img"));
        page.Find("#olc-qr-url").Input("https://lup.dk/library");
        Assert.Single(page.FindAll(".sample-qr img"));
        page.FindAll(".preset").Single(b => b.TextContent.Contains("Kolonner")).Click();
        Assert.Empty(api.Writes);
        page.Find(".control-actions .action").Click();
        page.WaitForAssertion(() => Assert.Single(api.Writes));
        var saved = Assert.Single(api.Writes);
        Assert.True(saved.Layout!.IsValid(saved));
        Assert.Equal("start", saved.Extras!.TimerAction);
        Assert.Equal("Parprogrammering", saved.Extras.TimerTitle);
        Assert.Equal(15, saved.Extras.TimerMinutes);
        Assert.Equal("https://lup.dk/library", saved.Extras.QrUrl);
        Assert.True(saved.Extras.ShowQuote);
        Assert.Null(saved.Quote);
    }

    [Fact]
    public async Task Extra_card_can_stand_alone_and_hidden_errors_do_not_block_it()
    {
        using var api = new ScreenApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<Styring>();
        page.WaitForElement("#olc-show-tip");
        page.Find("#olc-show-tip").Change(true);
        page.Find("#olc-show-qr").Change(true);
        page.Find("#olc-qr-url").Input("not a link");
        foreach (var id in new[] { "schedule", "teachers", "deployments", "qr" })
            page.Find("#olc-show-" + id).Change(false);
        Assert.False(page.Find(".control-actions .action").HasAttribute("disabled"));
        Assert.Equal(new OlcBox(0,0,12,12).GridStyle(), Assert.Single(page.FindAll(".designer-tile")).GetAttribute("style"));
        page.Find("#olc-show-tip").Change(false);
        Assert.True(page.Find(".control-actions .action").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Conflict_preserves_draft_and_requires_an_explicit_resubmission()
    {
        using var api = new ScreenApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<Styring>();
        page.WaitForElement("#olc-message");
        page.Find("#olc-message").Input("Husk pausen");
        api.Version = 2;
        page.Find(".control-actions .action").Click();

        page.WaitForElement(".conflict");
        Assert.Equal("Husk pausen", page.Find(".designer-tile .message-text").TextContent);
        Assert.True(page.Find(".control-actions .action").HasAttribute("disabled"));
        page.FindAll(".conflict button").Single(b => b.TextContent == "Behold min kladde").Click();
        Assert.Single(api.Writes);
        page.Find(".control-actions .action").Click();
        page.WaitForAssertion(() => Assert.Equal(2, api.Writes.Count));
        Assert.Equal(2L, api.Writes[1].Revision);
        Assert.Equal("Husk pausen", api.Writes[1].Message);
    }

    [Fact]
    public async Task Screen_status_reports_the_actual_theme_and_only_received_revisions()
    {
        using var api = new ScreenApi
        {
            Version = 3,
            Screens = [Screen("Nord", "christmas", 3), Screen("Syd", "dark", 2), Screen("Vest", "dark", 1, false)]
        };
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<Styring>();
        page.WaitForElement(".screen-row");
        Assert.Equal("2 online", page.Find(".online-count").TextContent);
        Assert.Equal("1 offline", page.Find(".offline-count").TextContent);
        var rows = page.FindAll(".screen-row");
        Assert.Contains("Jul", rows[0].TextContent);
        Assert.Contains("1920 × 1080", rows[0].TextContent);
        Assert.Contains("andet tema på skærmen", rows[0].TextContent);
        Assert.Contains("Afventer nye valg", rows[1].TextContent);
        Assert.Null(rows[2].QuerySelector(".screen-receipt"));
        api.Unavailable = true;
        page.Find(".screen-refresh").Click();
        page.WaitForAssertion(() => Assert.Contains("Ingen forbindelse", page.Find(".olc-screens").TextContent));
        Assert.Empty(page.FindAll(".online-count, .screen-receipt"));
    }

    [Fact]
    public async Task Polling_and_renaming_preserve_both_name_and_unsent_settings()
    {
        using var api = new ScreenApi { Screens = [Screen("Ukendt", "light", 0)] };
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<Styring>();
        page.WaitForElement(".screen-edit");
        page.Find("#olc-message").Input("Fælles opstart");
        page.Find(".screen-edit").Click();
        page.Find("#olc-screen-name").Input("Skærm ved døren");
        api.Screens = [api.Screens[0] with { Name = "Andet navn", Theme = "newyear" }];
        page.Find(".screen-refresh").Click();
        page.WaitForAssertion(() => Assert.Contains("Nytår", page.Find(".screen-meta").TextContent));
        page.Find(".screen-rename").Submit();
        page.WaitForAssertion(() => Assert.Equal("Skærm ved døren", page.Find(".screen-info strong").TextContent));
        Assert.Equal("Fælles opstart", page.Find(".designer-tile .message-text").TextContent);
        Assert.Empty(api.Writes);
    }

    [Fact]
    public async Task Music_changes_only_the_published_audio_and_keeps_the_unsent_message()
    {
        var speaker = Screen("Tavlen", "dark", 0);
        using var api = new ScreenApi { Screens = [speaker, Screen("Anden", "dark", 0, false)] };
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<Styring>();
        page.WaitForElement(".screen-row");
        page.Find("#olc-message").Input("Ikke klar endnu");
        page.Find("#olc-audio-volume").Input("35");
        page.Find(".room-audio .power").Click();
        page.WaitForAssertion(() => Assert.Contains("Sluk musik", page.Find(".room-audio .power").TextContent));
        var request = Assert.Single(api.Writes);
        Assert.Null(request.Message);
        Assert.Equal(new OlcRoomAudio(speaker.Id, true, 35), request.Extras?.Audio);
        Assert.Contains("Ikke klar endnu", page.Find(".designer-tile .message-text").TextContent);
        page.Find("#olc-audio-volume").Input("14");
        page.Find(".room-audio .apply").Click();
        page.WaitForAssertion(() => Assert.Equal(14, api.Writes.Last().Extras?.Audio?.Volume));
        page.Find("#olc-audio-source").Change("stream");
        page.Find("#olc-audio-url").Input("https://open.spotify.com/playlist/test");
        Assert.True(page.Find(".room-audio .apply").HasAttribute("disabled"));
        page.Find(".room-audio .power").Click();
        page.WaitForAssertion(() => Assert.False(api.Writes.Last().Extras?.Audio?.Enabled));
        Assert.All(api.Writes, w => Assert.Null(w.Message));
        page.Find(".control-actions .action").Click();
        page.WaitForAssertion(() => Assert.Equal("Ikke klar endnu", api.Writes.Last().Message));
        Assert.False(api.Writes.Last().Extras?.Audio?.Enabled);
    }

    [Fact]
    public async Task Music_needs_an_explicit_speaker_when_multiple_screens_are_online()
    {
        using var api = new ScreenApi { Screens = [Screen("Bord", "light", 0), Screen("Væg", "light", 0)] };
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<Styring>();
        page.WaitForElement(".screen-row");
        Assert.True(page.Find(".room-audio .power").HasAttribute("disabled"));
        page.Find("#olc-audio-screen").Change(api.Screens[1].Id.ToString());
        page.Find("#olc-audio-source").Change("stream");
        Assert.True(page.Find(".room-audio .power").HasAttribute("disabled"));
        page.Find("#olc-audio-url").Input("https://radio.example.org/live.mp3");
        page.Find(".room-audio .power").Click();
        page.WaitForAssertion(() => Assert.Equal(new OlcRoomAudio(api.Screens[1].Id, true, 20, "https://radio.example.org/live.mp3"),
            Assert.Single(api.Writes).Extras?.Audio));
    }

    private static OlcScreen Screen(string name, string theme, long revision, bool online = true) =>
        new(Guid.NewGuid(), name, theme, revision, 1920, 1080, DateTimeOffset.UtcNow, online);

    private sealed class ScreenApi : HttpMessageHandler
    {
        public int Requests { get; private set; }
        public OlcScreen[] Screens { get; set; } = [];
        public bool Unavailable { get; set; }
        public List<OlcDisplaySettings> Writes { get; } = [];
        public long Version { get; set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            if (request.RequestUri!.AbsolutePath == "/api/emojis")
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new[] {
                    new { id = Guid.NewGuid(), name = "vatson", contentUrl = "/images/vatson.webp", altText = "Vatson vinker" }
                }) };
            if (request.RequestUri!.AbsolutePath == "/api/olc/control/screens")
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                return Unavailable ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Screens) };
            }
            if (request.RequestUri.AbsolutePath.StartsWith("/api/olc/control/screens/", StringComparison.Ordinal))
            {
                Assert.Equal(HttpMethod.Put, request.Method);
                var name = (await request.Content!.ReadFromJsonAsync<OlcScreenName>(ct))!;
                var selected = Screens.Single(s => s.Id == Guid.Parse(request.RequestUri.Segments.Last()));
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(selected with { Name = name.Name }) };
            }
            Assert.Equal("/api/olc/control", request.RequestUri!.AbsolutePath);
            var settings = OlcDisplaySettings.Default with { Revision = Version, Theme = "dark" };
            var status = HttpStatusCode.OK;
            if (request.Method == HttpMethod.Put)
            {
                var value = (await request.Content!.ReadFromJsonAsync<OlcDisplaySettings>(ct))!;
                Writes.Add(value);
                if (value.Revision != Version) status = HttpStatusCode.Conflict;
                else settings = value with { Revision = ++Version };
            }
            return new HttpResponseMessage(status) { Content = JsonContent.Create(settings) };
        }
    }
}
