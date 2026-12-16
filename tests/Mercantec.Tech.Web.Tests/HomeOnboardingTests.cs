using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class HomeOnboardingTests
{
    [Theory]
    [InlineData("/student", "help", "/help")]
    [InlineData("/teacher", "tools", "/teacher/tools")]
    public async Task First_visit_follows_real_routes_and_only_saves_on_completion(string home, string lastStop, string lastPath)
    {
        using var api = new GuideApi(lastStop);
        await using var context = Setup(api);
        var nav = context.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/library");
        var page = Render(context, home, api.Account);
        Assert.Empty(api.Reads);
        await page.InvokeAsync(() => nav.NavigateTo(home + "?start=1"));
        page.WaitForAssertion(() => Assert.Contains("Trin 1 af 5", page.Markup));
        Assert.Contains("lupp/reactions/wave", page.Find(".speaker").GetAttribute("src"));
        foreach (var (path, speaker) in new[] { ("/courses", "gitmejsen"), ("/notes", "raymond"), ("/notifications", "iben"), (lastPath, lastStop == "help" ? "lupp" : "iben") })
        {
            page.Find("button.action").Click();
            Assert.Equal(nav.BaseUri.TrimEnd('/') + path, nav.Uri);
            Assert.Contains($"/{speaker}/", page.Find(".speaker").GetAttribute("src"));
        }
        Assert.Empty(api.Writes);
        page.Find("button.action").Click();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll("dialog")));
        Assert.EndsWith(home + "?start=1", nav.Uri);
        Assert.Equal(api.Account, Assert.Single(api.Writes));
        Assert.Equal("", Assert.Single(api.Reads));
    }

    [Theory]
    [InlineData("student")]
    [InlineData("teacher")]
    [InlineData("self")]
    public async Task Preview_can_go_back_and_reopen_without_saving_dismissal(string audience)
    {
        using var api = new GuideApi("help");
        await using var context = Setup(api);
        var nav = context.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/teacher/tools");
        var page = Render(context, "/teacher", api.Account);
        Assert.Empty(api.Reads);
        await page.InvokeAsync(() => page.Instance.PreviewAsync(audience));
        page.WaitForAssertion(() => Assert.Contains("Trin 1 af 5", page.Markup));
        page.Find("button.action").Click();
        Assert.EndsWith("/courses", nav.Uri);
        page.Find("button.secondary").Click();
        Assert.EndsWith("/teacher/tools", nav.Uri);
        Assert.Contains("Trin 1 af 5", page.Markup);
        await page.Find("dialog").TriggerEventAsync("onclose", EventArgs.Empty);
        Assert.Empty(page.FindAll("dialog"));
        await page.InvokeAsync(() => page.Instance.PreviewAsync(audience));
        for (var i = 0; i < 5; i++) page.Find("button.action").Click();
        Assert.EndsWith("/teacher/tools", nav.Uri);
        Assert.Equal(new[] { $"?preview={audience}", $"?preview={audience}" }, api.Reads);
        Assert.Empty(api.Writes);
    }

    [Fact]
    public async Task Escape_saves_once_and_a_failure_can_be_retried_without_blocking_navigation()
    {
        using var api = new GuideApi("help") { FailSave = true };
        await using var context = Setup(api);
        var nav = context.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/student");
        var page = Render(context, "/student", api.Account);
        page.Find("button.action").Click();
        await page.Find("dialog").TriggerEventAsync("onclose", EventArgs.Empty);
        Assert.Empty(page.FindAll("dialog"));
        Assert.EndsWith("/courses", nav.Uri);
        Assert.Single(api.Writes);
        api.FailSave = false;
        page.Find(".onboarding-save button").Click();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".onboarding-save")));
        await page.InvokeAsync(() => nav.NavigateTo("/student"));
        Assert.Single(api.Reads);
        Assert.Equal(2, api.Writes.Count);
    }

    [Fact]
    public async Task Custom_steps_cannot_navigate_off_site_and_browser_navigation_stops_the_tour()
    {
        using var api = new GuideApi("https://example.org/");
        await using var context = Setup(api);
        var nav = context.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/student");
        var page = Render(context, "/student", api.Account);
        for (var i = 0; i < 4; i++) page.Find("button.action").Click();
        Assert.EndsWith("/notifications", nav.Uri);
        Assert.Contains("Trin 5 af 5", page.Markup);
        await page.InvokeAsync(() => nav.NavigateTo("/library"));
        Assert.Empty(page.FindAll("dialog"));
        Assert.Empty(api.Writes);
    }

    private static BunitContext Setup(GuideApi api)
    {
        var context = new BunitContext();
        context.Services.AddSingleton(new HttpClient(api) { BaseAddress = new Uri("https://test.example/api/") });
        context.JSInterop.SetupModule("./js/onboarding.js").SetupVoid("showStep", _ => true).SetVoidResult();
        return context;
    }

    private static IRenderedComponent<HomeOnboarding> Render(BunitContext context, string home, Guid subject) =>
        context.Render<HomeOnboarding>(p => p.Add(c => c.Subject, subject).Add(c => c.HomePath, home));

    private sealed class GuideApi(string lastStop) : HttpMessageHandler
    {
        public Guid Account { get; } = Guid.NewGuid();
        public List<string> Reads { get; } = [];
        public List<Guid> Writes { get; } = [];
        public bool FailSave { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("/api/me/onboarding", request.RequestUri!.AbsolutePath);
            if (request.Method == HttpMethod.Put)
            {
                Writes.Add((await request.Content!.ReadFromJsonAsync<DismissOnboardingRequest>(cancellationToken))!.ExpectedSubject);
                return new(FailSave ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.NoContent);
            }
            Reads.Add(request.RequestUri.Query);
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new[] { "welcome", "courses", "notes", "notifications", lastStop }
                    .Select(stop => new OnboardingStepDto("Titel", "Indhold", stop)).ToArray())
            };
        }
    }
}
