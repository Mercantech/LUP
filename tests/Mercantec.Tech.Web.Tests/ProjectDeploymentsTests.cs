using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class ProjectDeploymentsTests
{
    private static readonly Guid Group = Guid.NewGuid(), Manual = Guid.NewGuid();
    private const string Repo = "Mercantec-GHC/sensor";
    private const string Path = "/api/projects/deployments";
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 30, 0, TimeSpan.Zero);
    private static readonly DeploymentEvent Failed = new("error", Now, Now, Now.AddSeconds(79), "Kompileringen fejlede.");
    private static readonly DeploymentService Service = new("s1", "Sensor API", "main", "Produktion", Failed,
        [new("https://sensor.example.org", "online", Now, 92)]);
    private static readonly DeploymentRepository GitHub = new(Repo, $"https://github.com/{Repo}", false, 4,
        [Service], [new("https://manuel.example.org", "offline", Now, null, Manual, 7)]);

    private sealed class Api(bool manage = false) : HttpMessageHandler
    {
        public DeploymentOverview Data = new([
            new(Group, "Åben bygård", "Små oddere", "H2", true, [], []),
            new(null, "Sensor", null, null, false, [GitHub], [])
        ], manage, true, Now, true);
        public HttpStatusCode Next = HttpStatusCode.OK;
        public List<(HttpMethod Method, string Path, string? Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal(LearningUiTestContext.AccountId.ToString(), request.Headers.GetValues(ProfileNameRules.SubjectHeader).Single());
            var path = request.RequestUri!.PathAndQuery;
            Requests.Add((request.Method, path, request.Content == null ? null : await request.Content.ReadAsStringAsync(token)));
            var code = Next;
            Next = HttpStatusCode.OK;
            if (code == HttpStatusCode.Conflict)
                return new(code) { Content = JsonContent.Create(new { error = "En anden underviser har ændret adressen." }) };
            if (code != HttpStatusCode.OK) return new(code);
            if (request.Method != HttpMethod.Get) return new(HttpStatusCode.NoContent);
            return new(code)
            {
                Content = path switch
                {
                    Path => JsonContent.Create(Data),
                    Path + "/services/s1/history" => JsonContent.Create(new[] {
                        Failed with { StartedAt = Now.AddDays(-1), FinishedAt = Now.AddDays(-1).AddSeconds(40), Error = null, Status = "done" }, Failed }),
                    _ => throw new InvalidOperationException(path)
                }
            };
        }
    }

    [Fact]
    public async Task Student_can_search_across_groups_and_unassigned_repos_without_extra_reads_or_teacher_actions()
    {
        Assert.False(PublicPageAccess.Allows("/projects/deployments?vis=offline"));
        var api = new Api();
        await using var ctx = await LearningUiTestContext.CreateAsync(api);
        var nav = ctx.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/projects/deployments?hold=H2&vis=arkiv");
        var page = ctx.Render<ProjectDeployments>();
        page.WaitForAssertion(() => Assert.Contains("Åben bygård", page.Find(".disclosure").TextContent));
        Assert.Single(page.FindAll(".deployment-row"));
        page.Find(".find input").Input("smaa BYGAARD");
        Assert.Single(page.FindAll(".deployment-row"));
        page.Find(".find input").Input("sensor");
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".deployment-row")));
        Assert.Contains("q=sensor", nav.Uri);
        page.Find(".results button").Click();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".deployment-row").Count));
        foreach (var filter in new[] { "uden-gruppe", "offline", "fejl" })
        {
            page.FindAll(".deployment-search select")[1].Change(filter);
            page.WaitForAssertion(() => Assert.Single(page.FindAll(".deployment-row")));
            Assert.Equal(GitHub.Url, page.Find("a.repo").GetAttribute("href"));
        }
        page.Find(".find input").Input("manuel.example.org");
        Assert.Equal("false", page.Find(".disclosure").GetAttribute("aria-expanded"));
        page.Find(".disclosure").Click();
        Assert.Equal("true", page.Find(".disclosure").GetAttribute("aria-expanded"));
        Assert.Contains("Kompileringen fejlede.", page.Find(".details").TextContent);
        Assert.Contains("1 min. 19 sek.", page.Find(".details").TextContent);
        Assert.Empty(page.FindAll(".editor"));
        Assert.Single(api.Requests);
        await page.InvokeAsync(ctx.Auth.LogoutLocalAsync);
        page.WaitForAssertion(() => Assert.DoesNotContain("sensor.example.org", page.Markup));
        Assert.Empty(page.FindAll(".deployment-row"));
    }

    [Fact]
    public async Task Independent_source_warnings_and_failed_reads_keep_last_good_data_and_open_history()
    {
        var api = new Api();
        api.Data = api.Data with { DokployComplete = false, UptimeAvailable = false };
        await using var ctx = await LearningUiTestContext.CreateAsync(api);
        var page = ctx.Render<ProjectDeployments>();
        page.WaitForAssertion(() => Assert.Contains("Dokploy mangler", page.Find(".warning").TextContent));
        Assert.Contains("UptimeDaddy", page.Find(".warning").TextContent);
        page.FindAll(".disclosure")[1].Click();
        Assert.Single(api.Requests);
        api.Next = HttpStatusCode.BadGateway;
        page.Find(".history-toggle").Click();
        page.WaitForAssertion(() => Assert.Contains("kunne ikke", page.Find(".history [role=alert]").TextContent));
        page.Find(".history button").Click();
        page.WaitForAssertion(() => Assert.Equal(3, page.FindAll(".history tbody tr").Count));
        Assert.Contains("Fejlet", page.Find(".history tbody tr").TextContent);
        api.Next = HttpStatusCode.ServiceUnavailable;
        page.Find(".refresh button").Click();
        page.WaitForAssertion(() => Assert.Contains("senest hentede", page.Find("[role=alert]").TextContent));
        Assert.NotEmpty(page.FindAll(".history tbody"));
        page.Find("[role=alert] button").Click();
        page.WaitForAssertion(() => Assert.Equal(6, api.Requests.Count));
        Assert.NotEmpty(page.FindAll(".history tbody"));
        Assert.Empty(page.FindAll("[role=alert]"));
    }

    [Fact]
    public async Task Teacher_can_move_repo_or_restore_automatic_link_and_preview_removes_controls()
    {
        var api = new Api(manage: true);
        await using var ctx = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = ctx.Render<ProjectDeployments>();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".disclosure").Count));
        page.FindAll(".disclosure")[1].Click();
        page.Find(".link-toggle").Click();
        page.Find(".editor select").Change(Group.ToString());
        api.Data = api.Data with { Projects = [api.Data.Projects[0] with { Repositories = [GitHub with { Manual = true, Version = 5 }] }] };
        page.Find(".save-link").Click();
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".disclosure")));
        Assert.Equal(HttpMethod.Put, api.Requests[1].Method);
        Assert.Equal(Path + "/links", api.Requests[1].Path);
        Assert.Equal(new SetDeploymentLink(Repo, Group, 4), await Body<SetDeploymentLink>(api, 1));
        page.Find(".disclosure").Click();
        page.Find(".link-toggle").Click();
        page.Find(".reset-link").Click();
        page.WaitForAssertion(() => Assert.Equal(5, api.Requests.Count));
        Assert.Equal(new SetDeploymentLink(Repo, null, 5), await Body<SetDeploymentLink>(api, 3));
        await page.InvokeAsync(() => ctx.ViewAs.EnterCourse("/courses"));
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".details")));
        page.Find(".disclosure").Click();
        Assert.Empty(page.FindAll(".editor"));
    }

    [Fact]
    public async Task Address_editor_keeps_conflicting_changes_and_distinguishes_group_and_repository()
    {
        var api = new Api(manage: true);
        await using var ctx = await LearningUiTestContext.CreateAsync(api, teacher: true);
        var page = ctx.Render<ProjectDeployments>();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".disclosure").Count));
        page.Find(".disclosure").Click();
        page.Find(".address-toggle").Click();
        page.Find(".editor input").Input("https://user@host.example.org/?q=1");
        page.Find(".save-address").Click();
        Assert.Single(api.Requests);
        Assert.Contains("HTTPS", page.Find("[role=alert]").TextContent);
        const string url = "https://group.example.org";
        page.Find(".editor input").Input(url);
        page.Find(".save-address").Click();
        page.WaitForAssertion(() => Assert.Equal(3, api.Requests.Count));
        Assert.Equal(HttpMethod.Post, api.Requests[1].Method);
        Assert.Equal(Path + "/addresses", api.Requests[1].Path);
        Assert.Equal(new SaveDeploymentAddress(Group, null, url), await Body<SaveDeploymentAddress>(api, 1));

        page.FindAll(".disclosure")[1].Click();
        page.Find(".repo-detail .address-toggle").Click();
        page.Find(".edit-address").Click();
        page.Find(".editor input").Input(url);
        api.Next = HttpStatusCode.Conflict;
        page.Find(".save-address").Click();
        page.WaitForAssertion(() => Assert.Contains("anden underviser har ændret", page.Find("[role=alert]").TextContent));
        Assert.Equal(url, page.Find(".editor input").GetAttribute("value"));
        Assert.Equal(HttpMethod.Put, api.Requests[3].Method);
        Assert.Equal(Path + $"/addresses/{Manual:D}", api.Requests[3].Path);
        Assert.Equal(new SaveDeploymentAddress(null, Repo, url, 7), await Body<SaveDeploymentAddress>(api, 3));
        ctx.Javascript.ConfirmResult = false;
        page.Find(".remove-address").Click();
        Assert.Equal(4, api.Requests.Count);
        ctx.Javascript.ConfirmResult = true;
        page.Find(".remove-address").Click();
        page.WaitForAssertion(() => Assert.Equal(6, api.Requests.Count));
        Assert.Equal(HttpMethod.Delete, api.Requests[4].Method);
        Assert.Equal(Path + $"/addresses/{Manual:D}?version=7", api.Requests[4].Path);
    }

    [Fact]
    public async Task Dashboard_shows_last_completion_even_after_a_failure_and_sorts_attempts_by_creation()
    {
        var api = new Api();
        var success = new DeploymentEvent("done", Now.AddMinutes(-30), Now.AddMinutes(-7), Now.AddMinutes(-6), null);
        var other = success with { CreatedAt = Now.AddMinutes(-12), StartedAt = Now.AddMinutes(-12), FinishedAt = Now.AddMinutes(-10) };
        var pending = new DeploymentEvent("queued", Now.AddMinutes(2), null, null, null);
        var attempts = Enumerable.Range(0, 5).Select(i => Failed with { CreatedAt = Now.AddMinutes(-i) }).ToArray();
        var group = api.Data.Projects[0] with { Repositories = [GitHub with
        {
            Services = [Service with { Recent = attempts, LastSuccess = success }]
        }] };
        var repo = api.Data.Projects[1] with { Repositories = [GitHub with
        {
            Services = [Service with { Key = "s2", Name = "Web", Recent = [pending, other], Latest = pending }]
        }] };
        api.Data = api.Data with { Projects = [repo, group] };
        await using var ctx = await LearningUiTestContext.CreateAsync(api);
        var page = ctx.Render<ProjectDeployments>();
        page.WaitForAssertion(() => Assert.Equal("Åben bygård", page.Find(".release-title").TextContent));
        Assert.Contains("Små oddere", page.Find(".team").TextContent);
        Assert.Contains("Sensor API udgivet på 1 min. 0 sek.", page.Find(".release-service").TextContent);
        Assert.Equal("https://sensor.example.org", page.Find(".visit").GetAttribute("href"));
        Assert.Equal(5, page.FindAll(".attempt").Count);
        Assert.Contains("I kø", page.Find(".attempt").TextContent);
        Assert.Contains("Web", page.Find(".attempt").TextContent);
        Assert.All(page.FindAll(".attempt").Skip(1), el => Assert.Contains("Fejlet", el.TextContent));
        page.Find(".attempt").Click();
        Assert.Equal("Web", page.Find(".service-name strong").TextContent);
        page.Find(".details-button").Click();
        Assert.Equal(2, page.FindAll(".details").Count);
        Assert.Single(api.Requests);
    }

    [Fact]
    public async Task Dashboard_celebrates_a_new_success_once_and_ignores_late_discovery_or_lost_sources()
    {
        var api = new Api();
        void SetSuccess(int minute, bool available = true)
        {
            var service = Service with { Latest = Failed with
                { Status = "done", Error = null, FinishedAt = Now.AddMinutes(minute) } };
            api.Data = api.Data with { UptimeAvailable = available, FetchedAt = Now.AddMinutes(3),
                Projects = [api.Data.Projects.Last() with { Repositories = [GitHub with { Services = [service] }] }] };
        }
        await using var ctx = await LearningUiTestContext.CreateAsync(api);
        SetSuccess(1);
        var page = ctx.Render<ProjectDeployments>();
        page.WaitForAssertion(() => Assert.Equal("Sensor", page.Find(".release-title").TextContent));
        Assert.Empty(page.FindAll(".team,.confetti"));
        SetSuccess(2, false);
        page.Find(".refresh button").Click();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".visit,.confetti")));
        SetSuccess(4);
        page.Find(".refresh button").Click();
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".confetti")));
        page.Find(".refresh button").Click();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".confetti")));
        Assert.Equal(4, api.Requests.Count);
        await page.InvokeAsync(ctx.Auth.LogoutLocalAsync);
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".deployment-dashboard")));
    }

    [Fact]
    public async Task Dashboard_has_no_invented_release_and_opens_a_service_outside_the_filters()
    {
        var api = new Api();
        await using var ctx = await LearningUiTestContext.CreateAsync(api);
        var nav = ctx.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/projects/deployments?hold=H2");
        var page = ctx.Render<ProjectDeployments>();
        page.WaitForAssertion(() => Assert.Contains("Hvem bliver først?", page.Find(".spotlight").TextContent));
        Assert.Empty(page.FindAll(".confetti,.visit"));
        Assert.Contains("Fejlet", page.Find(".attempt").TextContent);
        page.Find(".attempt").Click();
        page.WaitForAssertion(() => Assert.Equal("Sensor API", page.Find(".service-name strong").TextContent));
        Assert.DoesNotContain("hold=", nav.Uri);
        api.Data = api.Data with { Projects = [api.Data.Projects.First()], DokployComplete = false };
        page.Find(".refresh button").Click();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".attempt,.release-time,.visit")));
        Assert.Contains("henter", page.Find(".spotlight").TextContent);
    }

    [Fact]
    public async Task Dashboard_shows_duration_instead_of_repeating_the_project_name()
    {
        var api = new Api();
        var deployment = Service with { Name = "sensor", Latest = Failed with { Status = "done", Error = null } };
        api.Data = api.Data with { Projects = [api.Data.Projects[1] with
            { Repositories = [GitHub with { Services = [deployment] }] }] };
        await using var ctx = await LearningUiTestContext.CreateAsync(api);
        var page = ctx.Render<ProjectDeployments>();
        page.WaitForAssertion(() => Assert.Equal("Sensor", page.Find(".release-title").TextContent));
        Assert.Equal("Udgivet på 1 min. 19 sek.", page.Find(".release-service").TextContent.Trim());
        Assert.Equal("Varighed 1 min. 19 sek.", page.Find(".attempt .subject span").TextContent);
        Assert.DoesNotContain("Sensor / sensor", page.Find(".attempt").GetAttribute("title"));
    }

    private static async Task<T?> Body<T>(Api api, int index) =>
        await new StringContent(api.Requests[index].Body!).ReadFromJsonAsync<T>();
}
