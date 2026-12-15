using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Activity;
using Mercantec.Tech.Web.Pages.Ctf;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class CtfWorkshopTests
{
    private sealed class WorkshopApi : HttpMessageHandler
    {
        public Guid Id { get; } = Guid.NewGuid();
        public Guid Version { get; } = Guid.NewGuid();
        public CtfWorkshopDraft? Saved { get; private set; }
        public List<int> Verified { get; } = [];
        public string? Feedback { get; private set; }
        private bool reviewed;
        private CtfWorkshopDetail Detail()
        {
            var row = new CtfWorkshopRow(Id, Version, 1, Verified.Count + 1, "Farvekoder", "Grafik",
                reviewed ? "approved" : "review", DateTime.UtcNow, false, true);
            return new(row, Saved ?? new CtfWorkshopDraft(), [], "Find begge farver.", "", ["rød", "blå"], [.. Verified], [], !reviewed);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            static HttpResponseMessage Reply(object data) => new(HttpStatusCode.OK) { Content = JsonContent.Create(data, data.GetType()) };
            var path = req.RequestUri!.AbsolutePath;
            if (path == "/api/ctf/labs") return Reply(new CtfLabOverview(false, false, [], null, 0, 0, 0, []));
            if (path == "/api/ctf/workshop" && req.Method == HttpMethod.Post)
            {
                Saved = await req.Content!.ReadFromJsonAsync<CtfWorkshopDraft>(ct);
                return Reply(Detail());
            }
            if (path == "/api/ctf/workshop") return Reply(new CtfWorkshopIndex([], []));
            if (path == $"/api/ctf/workshop/{Id}") return Reply(Detail());
            var body = await req.Content!.ReadFromJsonAsync<CtfWorkshopAction>(ct);
            Assert.Equal(Verified.Count + 1, body!.Revision);
            if (path == $"/api/ctf/workshop/{Id}/check")
            {
                var idx = Array.IndexOf(Detail().Answers, body.Input);
                if (idx == -1) return new(HttpStatusCode.BadRequest) { Content = JsonContent.Create(new { error = "Ugyldigt flag" }) };
                Verified.Add(idx);
                return Reply(Detail());
            }
            if (path == $"/api/ctf/workshop/{Id}/approve")
            {
                Feedback = body.Input;
                reviewed = true;
                return Reply(Detail());
            }
            throw new InvalidOperationException(path);
        }
    }

    [Fact]
    public async Task Student_chooses_a_template_and_point_model_then_saves_a_private_draft()
    {
        using var api = new WorkshopApi();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<CtfWorkshop>();
        page.WaitForAssertion(() => Assert.Contains("Mine opgaver", page.Markup));
        Assert.DoesNotContain("Til vurdering", page.Markup);
        page.Find("button").Click();
        page.Find("input[maxlength='150']").Input("Målinger");
        page.Find("input[maxlength='64']").Change("Data");
        page.Find("textarea[maxlength='20000']").Change("Find summen.");
        page.Find("select:has(option[value='true'])").Change("true");
        page.Find("select:has(option[value='csv'])").Change("csv");
        page.Find("input[max='20']").Change("3");
        page.Find("select:has(option[value='falling'])").Change("falling");
        page.Find("button.primary").Click();
        page.WaitForAssertion(() => Assert.NotNull(api.Saved));
        Assert.Equal("Målinger", api.Saved!.Title);
        Assert.True(api.Saved.Dynamic);
        Assert.Equal("csv", api.Saved.Template);
        Assert.Equal(3, api.Saved.FlagCount);
        Assert.True(api.Saved.Drop > 0);
        page.WaitForAssertion(() => Assert.EndsWith($"/ctf/vaerksted/{api.Id}", context.Services.GetRequiredService<NavigationManager>().Uri));
        Assert.Empty(context.Javascript.Confirmations);
    }

    [Fact]
    public async Task Teacher_keeps_feedback_during_testing_and_can_only_approve_after_last_flag()
    {
        using var api = new WorkshopApi();
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<CtfWorkshop>(p => p.Add(c => c.SelectedId, api.Id).Add(c => c.IsTeacher, true));
        page.WaitForAssertion(() => Assert.True(page.Find("button.primary").HasAttribute("disabled")));
        page.Find("textarea").Input("Fin opgave");
        void Check(string input)
        {
            page.Find("input").Input(input);
            page.Find("form").Submit();
        }
        Check("test");
        page.WaitForAssertion(() => Assert.Contains("Ugyldigt flag", page.Markup));
        Check("blå");
        page.WaitForAssertion(() => Assert.Single(api.Verified));
        Assert.True(page.Find("button.primary").HasAttribute("disabled"));
        Check("rød");
        page.WaitForAssertion(() => Assert.False(page.Find("button.primary").HasAttribute("disabled")));
        page.Find("button.primary").Click();
        page.WaitForAssertion(() => Assert.Equal("Fin opgave", api.Feedback));
        page.WaitForAssertion(() => Assert.Contains("Godkendt", page.Markup));
        Assert.Empty(page.FindAll("form"));
        var item = new ActionCenterItem("ctf-review", "optional", null, null, null, api.Version, null,
            "Farvekoder", "CTF", null, State: "approved", TargetId: api.Id);
        Assert.Equal($"/ctf/vaerksted/{api.Id}?notice={api.Version}", ActionCenterPresentation.Href(item));
    }
}
