using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Pages.Ctf;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class CtfEventsTests
{
    private sealed class EventsApi : HttpMessageHandler
    {
        public Guid Id { get; } = Guid.NewGuid();
        public Guid TeamId { get; } = Guid.NewGuid();
        public Guid VersionId { get; } = Guid.NewGuid();
        public bool Member { get; set; }
        public bool Started { get; set; }
        public CtfEventSave? Saved { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            static HttpResponseMessage Reply(object data) => new(HttpStatusCode.OK) { Content = JsonContent.Create(data, data.GetType()) };
            var now = DateTime.UtcNow;
            var summary = new CtfEventSummary(Id, "Vinter-CTF", "Samarbejd om opgaverne.",
                now.AddHours(Started ? -1 : 1), now.AddHours(2), true, "self", 2, 4, 1, false,
                Member, Member ? TeamId : null, Member ? "Nord" : null, Member ? 2 : 1, 1, 1, Member);
            var path = req.RequestUri!.AbsolutePath;
            if (path == "/api/ctf/events" && req.Method == HttpMethod.Post)
            {
                Saved = await req.Content!.ReadFromJsonAsync<CtfEventSave>(ct);
                return Reply(Id);
            }
            if (path == "/api/ctf/events") return Reply(new CtfEventIndex(now, true, [summary]));
            if (path == "/api/ctf/events/catalog")
                return Reply(new CtfEventChallenge[]
                {
                    new(VersionId, Guid.NewGuid(), "Stjerne", "Data", 2, 500, 25, 100, 1, false, null, null, false)
                });
            if (path == $"/api/ctf/events/{Id}/assign")
            {
                var request = await req.Content!.ReadFromJsonAsync<CtfEventAssignment>(ct);
                Assert.Equal(TeamId, request!.TeamId);
                Member = true;
                return new(HttpStatusCode.NoContent);
            }
            if (path == $"/api/ctf/events/{Id}")
                return Reply(new CtfEventDetail(now, true, summary,
                    [new CtfEventRoster(TeamId, "Nord", Member ? ["Sky", "Orbit"] : ["Sky"], Member)], [], []));
            throw new InvalidOperationException(path);
        }
    }

    private static BunitContext Context(EventsApi api)
    {
        var ctx = new BunitContext();
        ctx.Services.AddSingleton(new HttpClient(api) { BaseAddress = new("http://localhost/api/") });
        return ctx;
    }

    [Fact]
    public async Task TeacherCanCreateGroupCompetitionWithChosenVersionAndDefaultLimits()
    {
        using var api = new EventsApi();
        await using var ctx = Context(api);
        var page = ctx.Render<CtfEvents>(p => p.Add(c => c.IsTeacher, true));
        page.WaitForAssertion(() => Assert.Contains("Ny konkurrence", page.Markup));
        page.FindAll("button").Single(button => button.TextContent.Contains("Ny konkurrence")).Click();
        page.WaitForAssertion(() => Assert.Single(page.FindAll("form")));
        page.Find("input[maxlength='140']").Input("Efterårs-CTF");
        page.Find("select").Change("teams");
        page.FindAll("select")[1].Change("groups");
        page.Find("input[type=checkbox]").Change(true);
        page.Find("form").Submit();
        page.WaitForAssertion(() => Assert.NotNull(api.Saved));
        Assert.Equal("Efterårs-CTF", api.Saved!.Title);
        Assert.True(api.Saved.TeamMode);
        Assert.Equal("groups", api.Saved.Formation);
        Assert.Equal(2, api.Saved.MinTeamSize);
        Assert.Equal(4, api.Saved.MaxTeamSize);
        Assert.Equal(api.VersionId, Assert.Single(api.Saved.VersionIds));
        Assert.Equal(DateTimeKind.Utc, api.Saved.StartsAtUtc.Kind);
        Assert.EndsWith($"/ctf/konkurrencer/{api.Id}", ctx.Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task ParticipantChoosesATeamBeforeStartAndCanSeeItUnderMyTeams()
    {
        using var api = new EventsApi();
        await using var ctx = Context(api);
        var page = ctx.Render<CtfEvents>(p => p.Add(c => c.SelectedId, api.Id));
        page.WaitForAssertion(() => Assert.Contains("Vælg team", page.Markup));
        page.FindAll("button").Single(button => button.TextContent.Trim() == "Vælg team").Click();
        page.WaitForAssertion(() => Assert.Contains("Orbit", page.Markup));
        Assert.DoesNotContain("Tilføj via alias", page.Markup);
        var teams = ctx.Render<CtfEvents>(p => p.Add(c => c.MyTeams, true));
        teams.WaitForAssertion(() => Assert.Contains("Nord", teams.Markup));
        Assert.Contains($"/ctf/konkurrencer/{api.Id}", teams.Markup);
        api.Started = true;
        var active = ctx.Render<CtfEvents>(p => p.Add(c => c.SelectedId, api.Id));
        active.WaitForAssertion(() => Assert.Contains($"/ctf/spil/{api.Id}", active.Markup));
        Assert.DoesNotContain("Vælg team", active.Markup);
        Assert.DoesNotContain("Afmeld mig", active.Markup);
    }
}
