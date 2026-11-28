using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class ProfileGitHubTests
{
    private static readonly DateTimeOffset Updated = new(2026, 11, 28, 9, 30, 0, TimeSpan.Zero);
    private static readonly GitHubAccountSummary First = new(10, "test-elev", "Testelev", Updated, Updated);
    private static readonly GitHubAccountSummary Second = new(11, null, null, Updated, null);

    [Fact]
    public async Task LinkPinsCurrentSubjectAndReturnsToTheProfileAtTheConfiguredAuthority()
    {
        using var api = new GitHubApi();
        using var context = await LearningUiTestContext.CreateAsync(api, configure: services =>
            services.Configure<AuthOptions>(options => options.Authority = "https://identity.example/"));
        var component = context.Render<ProfileGitHub>();
        var link = new Uri(component.Find("a.action").GetAttribute("href")!);
        var query = System.Web.HttpUtility.ParseQueryString(link.Query);
        Assert.Equal("https://identity.example/account/link/start", link.GetLeftPart(UriPartial.Path));
        Assert.Equal("github", query["provider"]);
        Assert.Equal(LearningUiTestContext.AccountId.ToString(), query["expectedSub"]);
        Assert.Equal("http://localhost/profile?github=return#github", query["returnUrl"]);
        Assert.Equal("https://identity.example/Account/LinkedAccounts",
            component.Find("a[href$='/Account/LinkedAccounts']").GetAttribute("href"));
        Assert.Contains("endnu ikke tilknyttet", component.Markup);
        Assert.Equal(1, api.Syncs);
    }

    [Fact]
    public async Task ProfileSyncsExistingAccountsAndReflectsRemovalOnReturnFromAuth()
    {
        using var api = new GitHubApi { Live = new([First, Second], PublicProfileUnavailable: true) };
        using var context = await LearningUiTestContext.CreateAsync(api);
        var component = context.Render<ProfileGitHub>();
        Assert.Equal(2, component.FindAll("li").Count);
        Assert.Equal("@test-elev", component.Find("a[href='https://github.com/test-elev']").TextContent);
        Assert.Contains("GitHub-konto #11", component.Markup);
        Assert.Contains("offentlige GitHub-oplysninger", component.Find("[role='alert']").TextContent);
        Assert.Contains("Profil hentet", component.Markup);
        api.Live = new([Second]);
        await component.InvokeAsync(component.Instance.OnReturnToProfile);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("li")));
        Assert.Empty(component.FindAll("[role='alert']"));
        Assert.DoesNotContain("test-elev", component.Markup);
        Assert.Equal(2, api.Syncs);
    }

    [Fact]
    public async Task ReturningDuringAnEarlierSyncReadsTheLatestAccounts()
    {
        var pending = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var api = new GitHubApi { FirstSync = pending.Task };
        using var context = await LearningUiTestContext.CreateAsync(api);
        var component = context.Render<ProfileGitHub>();
        await component.InvokeAsync(component.Instance.OnReturnToProfile);
        pending.SetResult(new(HttpStatusCode.OK) { Content = JsonContent.Create(new GitHubProfileState([First])) });
        component.WaitForAssertion(() =>
        {
            Assert.Equal(2, api.Syncs);
            Assert.Contains("endnu ikke tilknyttet", component.Markup);
            Assert.Empty(component.FindAll("li"));
        });
    }

    [Fact]
    public async Task OfflineSyncShowsSavedDataAndRetryRecovers()
    {
        using var api = new GitHubApi { Unavailable = true, Cached = new([First]) };
        using var context = await LearningUiTestContext.CreateAsync(api);
        var component = context.Render<ProfileGitHub>();
        Assert.Contains("senest gemte", component.Find("[role='alert']").TextContent);
        Assert.Equal("@test-elev", component.Find("li a").TextContent);
        api.Unavailable = false;
        component.Find("button").Click();
        component.WaitForAssertion(() => Assert.Empty(component.FindAll("li")));
        Assert.Empty(component.FindAll("[role='alert']"));
        Assert.Equal(1, api.CacheReads);
        Assert.Equal(1, api.ManualRefreshes);
    }

    [Theory]
    [InlineData("account_mismatch", "samme konto")]
    [InlineData("link_conflict", "anden Mercantec-konto")]
    [InlineData("cancelled", "afbrød")]
    [InlineData("provider_error", "kunne ikke bekræfte")]
    public async Task FailedLinkDisplaysAuthResultAndChecksActualAccounts(string code, string expected)
    {
        using var api = new GitHubApi();
        using var context = await LearningUiTestContext.CreateAsync(api);
        var component = context.Render<ProfileGitHub>(p => p.Add(x => x.LinkError, code));
        Assert.Contains(expected, component.Find("[role='alert']").TextContent);
        Assert.Empty(component.FindAll("li"));
        Assert.Equal(1, api.Syncs);
    }

    private sealed class GitHubApi : HttpMessageHandler
    {
        public GitHubProfileState Live { get; set; } = new([]);
        public GitHubProfileState Cached { get; set; } = new([]);
        public bool Unavailable { get; set; }
        public Task<HttpResponseMessage>? FirstSync { get; init; }
        public int Syncs { get; private set; }
        public int ManualRefreshes { get; private set; }
        public int CacheReads { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(LearningUiTestContext.AccountId.ToString(), Assert.Single(request.Headers.GetValues(ProfileNameRules.SubjectHeader)));
            if (request.Method == HttpMethod.Post)
            {
                Assert.Equal("/api/me/github/sync", request.RequestUri!.AbsolutePath);
                if (request.RequestUri.Query == "?refresh=true") ManualRefreshes++;
                Syncs++;
                if (Syncs == 1 && FirstSync is not null) return FirstSync;
                return Task.FromResult(Unavailable ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : Json(Live));
            }
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/api/me/github", request.RequestUri!.AbsolutePath);
            CacheReads++;
            return Task.FromResult(Json(Cached));
        }

        private static HttpResponseMessage Json(GitHubProfileState state) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(state) };
    }
}
