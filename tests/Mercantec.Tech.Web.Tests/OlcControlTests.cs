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
        Assert.Equal("Fælles opstart", page.Find(".preview-message").TextContent);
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
        Assert.Equal("Husk pausen", page.Find(".preview-message").TextContent);
        Assert.True(page.Find(".control-actions .action").HasAttribute("disabled"));
        page.FindAll(".conflict button").Single(b => b.TextContent == "Behold min kladde").Click();
        Assert.Single(api.Writes);
        page.Find(".control-actions .action").Click();
        page.WaitForAssertion(() => Assert.Equal(2, api.Writes.Count));
        Assert.Equal(2L, api.Writes[1].Revision);
        Assert.Equal("Husk pausen", api.Writes[1].Message);
    }

    private sealed class ScreenApi : HttpMessageHandler
    {
        public int Requests { get; private set; }
        public List<OlcDisplaySettings> Writes { get; } = [];
        public long Version { get; set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            Assert.Equal("/api/olc/control", request.RequestUri!.AbsolutePath);
            var settings = OlcDisplaySettings.Default with { Revision = Version };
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
