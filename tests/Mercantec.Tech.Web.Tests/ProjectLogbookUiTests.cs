using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Bunit;
using Bunit.TestDoubles;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class ProjectLogbookUiTests
{
    private static readonly DateOnly Today = new(2028, 2, 29);
    private static readonly DateOnly Yesterday = Today.AddDays(-1);
    private static readonly DateOnly Tomorrow = Today.AddDays(1);

    [Fact]
    public async Task CalendarShowsSavedEntriesWithoutPersonalQuestDetails()
    {
        using var api = new LogApi();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = Render(context, api);
        Assert.Contains("Kun eleven selv", page.WaitForElement(".sharing").TextContent);
        Assert.DoesNotContain("quest", page.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("2028-02-29", page.Find(".day[aria-current=date]").GetAttribute("data-date"));
        Assert.True(page.Find(".save-log").HasAttribute("disabled"));
        page.Find("textarea").Input("  !!! ");
        Assert.True(page.Find(".save-log").HasAttribute("disabled"));
        page.Find("textarea").Input("https://eksempel.dk");
        Assert.True(page.Find(".save-log").HasAttribute("disabled"));
        page.Find("textarea").Input("Jeg afprøvede løsningen");
        page.Find(".save-log").Click();
        page.WaitForAssertion(() => Assert.Equal("Din log er gemt.", page.Find(".save-status").TextContent));
        Assert.DoesNotContain("quest", page.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("XP", page.Markup);
        Assert.Equal(new SaveProjectLog(api.Owner, Today, "Jeg afprøvede løsningen", 0), Assert.Single(api.Saves));
        Assert.Contains("log gemt", page.Find(".day.written[aria-current=date]").GetAttribute("aria-label"));
        Assert.True(page.Find(".save-log").HasAttribute("disabled"));

        page.Find("textarea").Input("Jeg afprøvede løsningen og rettede en fejl");
        page.Find(".save-log").Click();
        page.WaitForAssertion(() => Assert.Equal("Din log er gemt.", page.Find(".save-status").TextContent));
        Assert.Equal(1, api.Saves.Last().Version);
        Assert.DoesNotContain("Du fik", page.Markup);
    }

    [Fact]
    public async Task Switching_people_and_dates_keeps_drafts_separate_and_warns_before_leaving()
    {
        using var api = new LogApi();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = Render(context, api);
        page.WaitForElement("textarea").Input("Mit ufærdige arbejde");
        page.Find($"[data-member='{api.Peer}']").Click();
        Assert.Equal("Balder skrev en test", page.WaitForElement(".read-text").TextContent);
        Assert.Empty(page.FindAll("textarea, .save-log"));
        Assert.DoesNotContain("Mit ufærdige arbejde", page.Markup);
        page.Find(".other-drafts button").Click();
        page.WaitForAssertion(() => Assert.Equal("Mit ufærdige arbejde", Text(page)));
        page.Find("[data-date='2028-02-28']").Click();
        page.WaitForAssertion(() => Assert.Equal("", Text(page)));
        page.Find("textarea").Input("I går arbejdede jeg med Git");
        page.Find(".save-log").Click();
        page.WaitForAssertion(() => Assert.Single(api.Saves));
        Assert.Equal(Yesterday, api.Saves.Single().Date);
        Assert.DoesNotContain("Du fik", page.Markup);
        page.Find(".date-tools button").Click();
        page.WaitForAssertion(() => Assert.Equal("Mit ufærdige arbejde", Text(page)));
        context.Javascript.ConfirmResult = false;
        var navigation = (BunitNavigationManager)context.Services.GetRequiredService<NavigationManager>();
        await page.InvokeAsync(() => navigation.NavigateTo("/projects/mine"));
        Assert.Equal(NavigationState.Prevented, navigation.History.First().State);
        Assert.Single(context.Javascript.Confirmations);
    }

    [Fact]
    public async Task Calendar_limits_navigation_to_the_period_and_preserves_read_only_access_to_older_entries()
    {
        using var api = new LogApi();
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = Render(context, api);
        Assert.True(page.WaitForElement(".previous").HasAttribute("disabled"));
        Assert.Empty(page.FindAll("[data-date='2028-02-26']"));
        page.Find(".next").Click();
        page.WaitForAssertion(() => Assert.Contains("marts", page.Find(".month-nav").TextContent));
        Assert.True(page.Find(".next").HasAttribute("disabled"));
        Assert.Empty(page.FindAll("[data-date='2028-03-03']"));
        page.Find("[data-date='2028-03-01']").Click();
        Assert.Contains("1. marts", page.WaitForElement(".read-info").TextContent);
        Assert.Empty(page.FindAll("textarea, .save-log"));
        page.Find(".history select").Change("2027-12-01");
        Assert.Equal("Prototypen virkede", page.WaitForElement(".read-text").TextContent);
        Assert.Contains("uden for", page.Find(".read-info").TextContent);
        Assert.Empty(page.FindAll("textarea, .save-log"));
        page.Find(".date-tools input").Change("2028-02-28");
        page.WaitForElement("textarea");
        Assert.Empty(api.Saves);
    }

    [Fact]
    public async Task Teacher_can_read_each_member_including_former_members_but_cannot_write()
    {
        using var api = new LogApi { Teacher = true };
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = Render(context, api);
        Assert.Single(page.WaitForElement(".authors").QuerySelectorAll("small"));
        page.Find($"[data-member='{api.Peer}']").Click();
        Assert.Equal("Balder skrev en test", page.WaitForElement(".read-text").TextContent);
        page.Find($"[data-member='{api.Former}']").Click();
        page.WaitForAssertion(() => Assert.Equal("Tidligere log", page.Find(".read-text").TextContent));
        Assert.Empty(page.FindAll("textarea, .save-log, .quest-info"));
        Assert.Empty(api.Saves);
    }

    [Fact]
    public async Task Teacher_feedback_is_per_student_per_day_and_preserves_drafts_without_editing_the_log()
    {
        using var api = new LogApi { Teacher = true, Completed = true };
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = Render(context, api);
        Assert.True(page.WaitForElement(".send-feedback").HasAttribute("disabled"));
        Assert.Empty(page.FindAll(".save-log"));
        page.Find(".log-feedback textarea").Input("Se på sensorens målinger.");
        page.Find($"[data-member='{api.Peer}']").Click();
        page.WaitForAssertion(() => Assert.Equal("Balder skrev en test", page.Find(".read-text").TextContent));
        Assert.Equal("", Text(page));
        page.Find(".other-drafts button").Click();
        page.WaitForAssertion(() => Assert.Equal("Se på sensorens målinger.", Text(page)));
        page.Find(".send-feedback").Click();
        page.WaitForAssertion(() => Assert.Contains("Se på sensorens målinger.", page.Find(".log-feedback article").TextContent));
        Assert.Contains("Sofie", page.Find(".log-feedback article").TextContent);
        Assert.Contains("feedback", page.Find(".day[aria-current=date]").GetAttribute("aria-label"));
        var sent = Assert.Single(api.Feedback);
        Assert.Equal((api.Owner, Today, 1), (sent.MemberId, sent.Date, sent.EntryVersion));
        Assert.NotEqual(Guid.Empty, sent.RequestId);
        Assert.Empty(api.Saves);
        Assert.Equal("Dagens arbejde", page.Find(".read-text").TextContent);
        page.Find("[data-date='2028-02-28']").Click();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".log-feedback")));
    }

    [Fact]
    public async Task Conflict_loads_the_new_version_beside_the_unsaved_text_and_requires_an_explicit_choice()
    {
        using var api = new LogApi { NextFailure = HttpStatusCode.Conflict };
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = Render(context, api);
        page.WaitForElement("textarea").Input("Mit forslag");
        page.Find(".save-log").Click();
        Assert.Equal("Rettet på en anden enhed", page.WaitForElement(".comparison .read-text").TextContent);
        Assert.Equal("Mit forslag", Text(page));
        Assert.True(page.Find(".save-log").HasAttribute("disabled"));
        page.Find(".choices button").Click();
        page.Find(".save-log").Click();
        page.WaitForAssertion(() => Assert.Equal(3, api.Saves.Last().Version));
        Assert.Equal("Mit forslag", api.Saves.Last().Text);
        Assert.Empty(page.FindAll(".comparison"));
        Assert.DoesNotContain("Du fik", page.Markup);
    }

    [Fact]
    public async Task Failed_save_keeps_the_draft_and_paused_quests_make_no_reward_promise()
    {
        using var api = new LogApi { Paused = true, NextFailure = HttpStatusCode.ServiceUnavailable };
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = Render(context, api);
        page.WaitForElement("textarea").Input("Min test");
        Assert.DoesNotContain("quest", page.Markup, StringComparison.OrdinalIgnoreCase);
        page.Find(".save-log").Click();
        Assert.Contains("bevaret", page.WaitForElement("[role=alert]").TextContent);
        Assert.Equal("Min test", Text(page));
        page.Find(".save-log").Click();
        page.WaitForAssertion(() => Assert.Equal("Din log er gemt.", page.Find(".save-status").TextContent));
        Assert.DoesNotContain("XP", page.Markup);
        Assert.Contains("log gemt", page.Find(".day.written[aria-current=date]").GetAttribute("aria-label"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Overview_links_to_the_notebook_and_reflects_actual_written_status(bool completed)
    {
        using var api = new LogApi { Completed = completed };
        await using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<ProjectLogbookToday>(p => p.Add(c => c.Project, api.Card));
        var link = page.WaitForElement("a.today-log");
        Assert.Equal($"/projects/group/{api.Id}/notes", link.GetAttribute("href"));
        Assert.Contains(completed ? "Læs dagens log" : "Skriv dagens log", link.TextContent);
        Assert.Contains(completed ? "Dagens log er gemt." : "Hvad har du arbejdet med i dag?", link.TextContent);
        Assert.DoesNotContain("quest", link.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("XP", link.TextContent);
    }

    [Fact]
    public async Task Teacher_overview_does_not_fetch_a_pupils_daily_entry()
    {
        using var api = new LogApi { Teacher = true };
        await using var context = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = context.Render<ProjectLogbookToday>(p => p.Add(c => c.Project, api.Card));
        Assert.Empty(page.FindAll(".today-log"));
        Assert.Equal(0, api.Requests);
    }

    private static IRenderedComponent<ProjectDailyLog> Render(LearningUiTestContext context, LogApi api) =>
        context.Render<ProjectDailyLog>(p => p.Add(c => c.ProjectId, api.Id).Add(c => c.CanManage, api.Teacher));

    private static string Text(IRenderedComponent<ProjectDailyLog> page) =>
        page.Find("textarea").GetAttribute("value") ?? page.Find("textarea").TextContent;

    private sealed class LogApi : HttpMessageHandler
    {
        public Guid Id { get; } = Guid.NewGuid();
        public Guid Owner { get; } = Guid.NewGuid();
        public Guid Peer { get; } = Guid.NewGuid();
        public Guid Former { get; } = Guid.NewGuid();
        public bool Teacher { get; init; }
        public bool Paused { get; init; }
        public bool Completed { get; set; }
        public HttpStatusCode? NextFailure { get; set; }
        public List<AddProjectLogFeedback> Feedback { get; } = [];
        public List<SaveProjectLog> Saves { get; } = [];
        public int Requests { get; private set; }
        public ProjectCard Card => new(Id, Guid.NewGuid(), Guid.NewGuid(), "H2", "", "", "Ugler", "", "Ugler", "", "",
            Yesterday, Tomorrow, 1, Teacher, !Teacher, ["Freja", "Balder"], [], [], null, 0, 3, "", "", false, [], false, false, false);
        private readonly Dictionary<DateOnly, (string Text, int Version)> _saved = new()
        {
            [new(2027, 12, 1)] = ("Prototypen virkede", 2)
        };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            var feedback = request.Method == HttpMethod.Post;
            Assert.Equal($"/api/group-projects/{Id}/logbook" + (feedback ? "/feedback" : ""), request.RequestUri!.AbsolutePath);
            var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
            var member = Guid.TryParse(query["memberId"], out var id) ? id : Owner;
            var day = query["date"] is string date ? DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture) : Today;
            if (feedback)
            {
                var response = (await request.Content!.ReadFromJsonAsync<AddProjectLogFeedback>(ct))!;
                Feedback.Add(response);
                member = response.MemberId;
                day = response.Date;
            }
            var awarded = false;
            if (request.Method == HttpMethod.Put)
            {
                var body = (await request.Content!.ReadFromJsonAsync<SaveProjectLog>(ct))!;
                Saves.Add(body);
                Assert.Equal(Owner, body.MemberId);
                day = body.Date;
                if (NextFailure is { } failure)
                {
                    NextFailure = null;
                    if (failure == HttpStatusCode.Conflict)
                    {
                        _saved[day] = ("Rettet på en anden enhed", 3);
                        Completed = true;
                    }
                    return new(failure);
                }
                _saved[day] = (body.Text, body.Version + 1);
                if (day == Today && !Paused && !Completed) awarded = Completed = true;
            }
            if (Completed) _saved.TryAdd(Today, ("Dagens arbejde", 1));
            var (text, version) = member == Owner ? _saved.GetValueOrDefault(day, ("", 0)) :
                (member == Peer ? "Balder skrev en test" : "Tidligere log", 1);
            var first = Yesterday.AddDays(-1);
            var last = Tomorrow.AddDays(1);
            var result = new ProjectLogbook(Id, Today, first, last, Paused,
                [new(Owner, "Freja", !Teacher, false, _saved.ContainsKey(Today), Completed),
                 new(Peer, "Balder", false, false, true, false), new(Former, "Viggo", false, true, true, false)],
                member, day, !Teacher && member == Owner && day <= Today && day >= first, text, version, null,
                member == Owner ? _saved.Keys.ToArray() : [Today], Completed && member == Owner ? [Today] : [],
                member == Owner && Completed, 20, 10, AwardedNow: awarded,
                Feedback: Feedback.Where(f => f.MemberId == member && f.Date == day)
                    .Select(f => new ProjectLogFeedbackView("Sofie", DateTimeOffset.UtcNow, f.Text, f.EntryVersion)).ToArray(),
                FeedbackDays: Feedback.Where(f => f.MemberId == member).Select(f => f.Date).ToArray(),
                CanGiveFeedback: Teacher && version > 0 && member != Former && day <= Today && day >= first);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(result) };
        }
    }
}
