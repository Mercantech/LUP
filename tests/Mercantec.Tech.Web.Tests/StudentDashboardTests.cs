using System.Net;
using System.Net.Http.Json;
using System.Web;
using Bunit;
using Bunit.TestDoubles;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Activity;
using Mercantec.Tech.Web.Avatars;
using Mercantec.Tech.Web.Demo;
using Mercantec.Tech.Web.Navigation;
using Mercantec.Tech.Web.Pages.Student;
using Mercantec.Tech.Web.ProfileNames;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class StudentDashboardTests
{
    [Fact]
    public async Task Overview_uses_active_holds_and_real_student_destinations()
    {
        var api = new DashboardApi();
        await using var context = await Setup(api);
        var page = context.Render<Dashboard>();
        page.WaitForElement(".student-home[data-ready=true]");

        Assert.Equal(["Zebra", "Alfa"], page.FindAll(".student-hold-row h3 a").Select(a => a.TextContent));
        var row = page.Find(".student-hold-row");
        foreach (var view in new[] { "overview", "content", "quests", "groups", "materials" })
            Assert.NotNull(row.QuerySelector($"a[href='/courses/{api.Favorite.ForloebId}?view={view}']"));
        foreach (var route in new[] { "/student/calendar", "/afleveringer", "/notebook", "/journal", "/lectio", "/help" })
            Assert.NotEmpty(page.FindAll($"a[href='{route}']"));
        Assert.Empty(page.FindAll("a[href^='/learning'], a[href='/calendar'], a[href^='/teacher']"));
        Assert.DoesNotContain("Eksempelforløb", page.Markup);
        Assert.DoesNotContain("lc.mags.dk", page.Markup);
        Assert.DoesNotContain("Arkiveret", page.Markup);
        Assert.Single(page.FindAll(".task-row"));
        Assert.Equal($"/quests/{api.Quest}?workspace={api.Favorite.ForloebId}&hold={api.Favorite.HoldId}",
            page.Find(".task-row").GetAttribute("href"));

        api.Items = [];
        await page.InvokeAsync(() => context.Services.GetRequiredService<ActionCenterService>().RefreshAsync(force: true));
        Assert.Empty(page.FindAll(".task-row"));
        Assert.Contains("ingen åbne opgaver", page.Find(".student-tasks").TextContent);
    }

    [Fact]
    public async Task Only_archived_holds_offer_help_instead_of_sample_content()
    {
        var api = new DashboardApi();
        api.Holds = [api.Archived];
        await using var context = await Setup(api);
        var page = context.Render<Dashboard>();
        page.WaitForElement(".student-holds a[href^='/help?guide=mit-hold']");
        Assert.Empty(page.FindAll(".student-hold-row, .task-row, .student-week, a[href^='/learning']"));
        Assert.NotEmpty(page.FindAll("a[href='/courses']"));
    }

    [Theory]
    [InlineData("holds/mine", ".student-holds", ".student-hold-row")]
    [InlineData("calendar/holds", ".student-week", ".agenda-row")]
    [InlineData("me/actions", ".student-tasks", ".task-row")]
    public async Task Failed_requests_offer_a_local_retry_instead_of_an_empty_state(string path, string section, string result)
    {
        var api = new DashboardApi { Failing = path };
        await using var context = await Setup(api);
        var page = context.Render<Dashboard>();
        page.WaitForElement($"{section} [role=alert]");
        Assert.Empty(page.FindAll($"{section} .quiet, {section} .week-note, {section} a[href^='/help?guide=mit-hold']"));
        var button = page.Find($"{section} button");
        Assert.Equal("Prøv igen", button.TextContent);
        api.Failing = null;
        button.Click();
        page.WaitForElement(result);
        Assert.Empty(page.FindAll($"{section} [role=alert]"));
        Assert.Equal(2, api.Requests.Count(uri => uri.AbsolutePath == "/api/" + path));
    }

    [Fact]
    public async Task Teacher_preview_requests_only_the_selected_pupil_and_clears_their_data_on_switch()
    {
        var api = new DashboardApi();
        await using var context = await Setup(api, teacher: true);
        var pupil = Guid.NewGuid();
        context.ViewAs.Enter("linked", "Nora Hansen", authSub: pupil);
        var page = context.Render<Dashboard>();
        page.WaitForElement(".student-home[data-ready=true]");
        Assert.Equal("Hej, Nora", page.Find("h1").TextContent);
        Assert.NotEmpty(page.FindAll(".student-hold-row, .task-row"));
        Assert.Empty(page.FindAll(".favorite-shortcuts, .student-progress, a[href='/notebook'], a[href='/journal'], a[href='/student/cv']"));
        Assert.Equal(["/api/calendar/holds", "/api/holds/mine", "/api/me/actions"],
            api.Requests.Select(uri => uri.AbsolutePath).Order());
        Assert.All(api.Requests, uri => Assert.Equal(pupil.ToString(), HttpUtility.ParseQueryString(uri.Query)["asUser"]));

        api.Requests.Clear();
        await page.InvokeAsync(() => context.ViewAs.Enter("unlinked", "Maja Jensen"));
        Assert.Equal("Hej, Maja", page.Find("h1").TextContent);
        Assert.Contains("ingen tilknyttet LUP-konto", page.Find(".student-holds").TextContent);
        Assert.Empty(page.FindAll(".student-hold-row, .student-tasks, .student-week, a[href='/notifications']"));
        Assert.Single(page.FindAll("a[href='/lectio']"));
        Assert.Empty(api.Requests);
    }

    [Fact]
    public async Task Course_preview_links_back_to_the_course_without_loading_personal_data()
    {
        var api = new DashboardApi();
        await using var context = await Setup(api, teacher: true);
        var url = $"/courses/{api.Favorite.ForloebId}?view=content";
        context.ViewAs.EnterCourse(url);
        var page = context.Render<Dashboard>();
        Assert.Equal(url, page.Find(".student-holds a").GetAttribute("href"));
        Assert.Empty(page.FindAll(".student-lectio, .student-week, .student-tasks, .student-progress, .favorite-shortcuts"));
        Assert.Empty(api.Requests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Saved_learning_default_is_replaced_without_duplicates_or_overwriting_custom_favorites(bool hasAssignments)
    {
        var api = new DashboardApi();
        List<FavoriteShortcut> items = [new("/learning", "Min læring", "Forløb, fag og emner.", "book"),
            new("/journal", "Min egen titel", "", "file")];
        if (hasAssignments) items.Add(new("/afleveringer", "Mine kladder", "", "target"));
        api.Favorites = new(Guid.NewGuid(), items);
        await using var context = await Setup(api);
        var page = context.Render<Dashboard>();
        page.WaitForElement(".favorite-shortcuts .navigation-card");
        Assert.Equal(hasAssignments ? ["Min egen titel", "Mine kladder"] : new[] { "Quests og afleveringer", "Min egen titel" },
            page.FindAll(".favorite-shortcuts h3").Select(h => h.TextContent.Trim()));
        Assert.Empty(page.FindAll(".favorite-shortcuts a[href='/learning']"));
        Assert.Single(page.FindAll(".favorite-shortcuts a[href='/afleveringer']"));
    }

    private static async Task<LearningUiTestContext> Setup(DashboardApi api, bool teacher = false)
    {
        var context = await LearningUiTestContext.CreateAsync(api, teacher, configure: services =>
        {
            services.AddSingleton<IAvatarClient, AvatarClient>();
            services.AddSingleton<DemoWorld>();
            services.AddSingleton<FavoriteShortcutsState>();
            services.AddSingleton<ProfileNameState>();
        });
        context.ComponentFactories.AddStub<StudentLectio>();
        return context;
    }

    private sealed class DashboardApi : HttpMessageHandler
    {
        public readonly MyHoldCard Favorite = Hold("Zebra") with { IsFavorite = true };
        public readonly MyHoldCard Archived = Hold("Arkiveret") with { Archived = true };
        public readonly Guid Quest = Guid.NewGuid();
        public readonly List<Uri> Requests = [];
        public MyHoldCard[] Holds;
        public ActionCenterItem[] Items;
        public FavoriteShortcutsDto Favorites = new(null, []);
        public string? Failing;

        public DashboardApi()
        {
            Holds = [Hold("Alfa"), Archived, Favorite];
            Items = [TaskFor(Archived, Guid.NewGuid()), TaskFor(Favorite, Quest)];
        }

        private static MyHoldCard Hold(string name) =>
            new(Guid.NewGuid(), Guid.NewGuid(), name, "Datatekniker", null, DateTimeOffset.UtcNow, 0, 0, [], false, false);

        private static ActionCenterItem TaskFor(MyHoldCard hold, Guid id) =>
            new("submission", "important", hold.HoldId, hold.ForloebId, null, id, null, "SQL", hold.HoldName, null);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            var uri = request.RequestUri!;
            Requests.Add(uri);
            var path = uri.AbsolutePath["/api/".Length..];
            if (path == Failing)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = JsonContent.Create(new { }) });
            object result = path switch
            {
                "holds/mine" => Holds,
                "me/actions" => new ActionCenterSnapshot(DateTimeOffset.UtcNow, Items),
                "me/favorite-shortcuts" => Favorites,
                "calendar/holds" => new HoldCalendarOverview(
                    [new(Favorite.HoldId, Favorite.ForloebId, Favorite.HoldName, false)], [],
                    [new(Quest, Favorite.HoldId, "SQL", DateTimeOffset.UtcNow.AddDays(1))], []),
                _ => throw new InvalidOperationException(path)
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(result) });
        }
    }
}
