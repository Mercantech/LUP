using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using HoldsPage = Mercantec.Tech.Web.Pages.Courses.Index;

namespace Mercantec.Tech.Web.Tests;

public sealed class MyHoldsUiTests
{
    [Fact]
    public async Task Teacher_can_rename_a_hold_and_filter_by_favorites_and_lectio_source()
    {
        using var api = new HoldApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<HoldsPage>();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".hold-card").Count));

        page.Find("button[aria-label='Omdøb H1A']").Click();
        page.Find(".hold-rename input").Input("Backend november");
        page.Find(".hold-rename").Submit();
        page.WaitForAssertion(() => Assert.Contains("Backend november", page.Find(".hold-card h2").TextContent));
        Assert.Equal("Backend november", api.SavedName);

        page.Find("button[aria-label='Favorit: Backend november']").Click();
        page.WaitForAssertion(() => Assert.NotNull(page.Find("button[aria-label='Favorit: Backend november'][aria-pressed='true']")));
        Assert.True(api.SavedFavorite);
        page.Find(".hold-favorites-filter input").Change(true);
        Assert.Single(page.FindAll(".hold-card"));
        Assert.Contains("Backend november", page.Find(".hold-card").TextContent);
        Assert.Contains("2 uden LUP-konto", page.Find(".hold-card").TextContent);

        page.Find(".hold-filters select").Change("manual");
        Assert.Empty(page.FindAll(".hold-card"));
        Assert.Contains("Ingen hold matcher", page.Markup);
    }

    [Fact]
    public async Task Teacher_can_choose_an_elective_template_and_create_with_its_default_name()
    {
        using var api = new HoldApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<HoldsPage>();
        page.Find("button[aria-controls='manual-hold-create']").Click();

        Assert.True(page.Find("#manual-hold-create button[type=submit]").HasAttribute("disabled"));
        page.FindAll(".hold-template-type").Single(label => label.TextContent.Trim() == "Valgfag")
            .QuerySelector("input")!.Change("elective");
        page.Find(".hold-template-select select").Change("machine-learning");

        Assert.Contains("fag og målpinde", page.Find(".hold-template-summary").TextContent);
        Assert.Equal("Machine Learning", page.Find("#manual-hold-create input[maxlength=200]").GetAttribute("placeholder"));
        Assert.False(page.Find("#manual-hold-create button[type=submit]").HasAttribute("disabled"));
        page.Find("#manual-hold-create").Submit();
        page.WaitForAssertion(() => Assert.Equal("machine-learning", api.TemplateSlug));
    }

    [Fact]
    public async Task Teacher_can_preview_and_opt_in_to_standard_quests_from_the_selected_main_course()
    {
        using var api = new HoldApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<HoldsPage>();
        page.Find("button[aria-controls='manual-hold-create']").Click();
        page.FindAll(".hold-template-type").Single(label => label.TextContent.Trim() == "Hovedforløb")
            .QuerySelector("input")!.Change("main");
        page.WaitForElement(".quest-option input").Change(true);
        page.Find(".hold-template-select select").Change("h2");
        var checkbox = page.WaitForElement(".quest-option input");
        Assert.False(checkbox.HasAttribute("checked"));
        Assert.Contains("Quest til h2", page.Find(".hold-standard-quests").TextContent);
        checkbox.Change(true);
        page.Find("#manual-hold-create").Submit();
        page.WaitForAssertion(() => Assert.Equal("h2", api.TemplateSlug));
        Assert.True(api.IncludesStandardQuests);
    }

    [Fact]
    public async Task Teacher_can_archive_restore_and_confirm_permanent_deletion()
    {
        using var api = new HoldApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<HoldsPage>();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".hold-card").Count));

        page.Find(".hold-card .hold-manage-options button:nth-of-type(2)").Click();
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".hold-card")));
        Assert.True(api.Archived);
        Assert.Contains("flyttet til Arkiv", page.Find(".hold-list-notice").TextContent);

        page.Find(".hold-list-switch button:nth-of-type(2)").Click();
        Assert.Contains("H1A", page.Find(".hold-card h2").TextContent);
        page.Find(".hold-card .hold-manage-options button:nth-of-type(2)").Click();
        page.WaitForAssertion(() => Assert.Contains("Ingen arkiverede hold", page.Markup));
        Assert.False(api.Archived);

        page.Find(".hold-list-switch button:first-child").Click();
        page.Find(".hold-card .hold-manage-options button:nth-of-type(3)").Click();
        var confirmation = page.Find(".hold-delete button[type=submit]");
        Assert.True(confirmation.HasAttribute("disabled"));
        page.Find(".hold-delete input").Input("H1");
        Assert.True(page.Find(".hold-delete button[type=submit]").HasAttribute("disabled"));

        page.Find(".hold-delete input").Input("H1A");
        Assert.False(page.Find(".hold-delete button[type=submit]").HasAttribute("disabled"));
        api.BlockDelete = true;
        page.Find(".hold-delete").Submit();
        page.WaitForAssertion(() => Assert.Contains("Tilknyttet indhold blokerer", page.Find(".hold-message[role=alert]").TextContent));
        Assert.Equal(2, page.FindAll(".hold-card").Count);

        api.BlockDelete = false;
        page.Find(".hold-delete").Submit();
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".hold-card")));
        Assert.Equal("H1A", api.ConfirmedName);
        Assert.Contains("er slettet", page.Find(".hold-list-notice").TextContent);
    }

    private sealed class HoldApi : HttpMessageHandler
    {
        private readonly Guid _imported = Guid.NewGuid();
        public string? SavedName { get; private set; }
        public string? TemplateSlug { get; private set; }
        public bool SavedFavorite { get; private set; }
        public bool IncludesStandardQuests { get; private set; }
        public bool Archived { get; private set; }
        public bool BlockDelete { get; set; }
        public string? ConfirmedName { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/holds/mine")
            {
                var created = DateTimeOffset.UtcNow;
                return new(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new[]
                    {
                        new MyHoldCard(_imported, Guid.NewGuid(), "H1A", "C# og databaser", null,
                            created, 12, 2, [new("lectio-h1a", "H1A")], true, false, Archived: Archived),
                        new MyHoldCard(Guid.NewGuid(), Guid.NewGuid(), "Manuelt hold", "Manuelt hold", null,
                            created, 4, 0, [], true, false)
                    })
                };
            }
            if (path is "/api/course-templates/h1/quests" or "/api/course-templates/h2/quests")
            {
                var quest = new StandardQuestView(Guid.NewGuid(), $"Quest til {path.Split('/')[3]}", "Beskrivelse", "individual", "main", true, 1);
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new[] { quest }) };
            }
            if (request.Method == HttpMethod.Post && path == "/api/forloeb")
            {
                var body = await request.Content!.ReadFromJsonAsync<System.Text.Json.JsonElement>(ct);
                TemplateSlug = body.GetProperty("templateSlug").GetString();
                IncludesStandardQuests = body.GetProperty("includeStandardQuests").GetBoolean();
                return new(HttpStatusCode.Created) { Content = JsonContent.Create(new { id = Guid.NewGuid() }) };
            }
            if (request.Method == HttpMethod.Patch && path == $"/api/holds/{_imported:D}/name")
            {
                SavedName = (await request.Content!.ReadFromJsonAsync<RenameHold>(ct))?.Name;
                return new(HttpStatusCode.NoContent);
            }
            if (request.Method == HttpMethod.Put && path == $"/api/holds/{_imported:D}/favorite")
            {
                SavedFavorite = true;
                return new(HttpStatusCode.NoContent);
            }
            if (request.Method == HttpMethod.Put && path == $"/api/holds/{_imported:D}/archive")
            {
                Archived = (await request.Content!.ReadFromJsonAsync<SetHoldArchived>(ct))!.Archived;
                return new(HttpStatusCode.NoContent);
            }
            if (request.Method == HttpMethod.Delete && path == $"/api/holds/{_imported:D}")
            {
                ConfirmedName = (await request.Content!.ReadFromJsonAsync<ConfirmHoldDeletion>(ct))?.Name;
                return BlockDelete ? new(HttpStatusCode.Conflict) { Content = JsonContent.Create(new { error = "hold_in_use" }) }
                    : new(HttpStatusCode.NoContent);
            }
            return new(HttpStatusCode.NotFound);
        }
    }
}
