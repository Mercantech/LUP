using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.Components;
using Mercantec.Tech.Web.Easter;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Tests;

public sealed class EasterHuntTests
{
    [Fact]
    public async Task Guest_sees_an_automatic_honest_demo_and_never_writes_shared_points()
    {
        using var api = new HuntApi();
        await using var context = new HuntContext(api, guest: true);
        await context.Auth.InitializeAsync();
        var component = context.Render<EasterEggHunt>();
        await component.InvokeAsync(() => component.Instance.SetHuntEnvironment(true));
        Assert.Single(component.FindAll("[data-easter-egg]"));
        component.Find("[data-easter-egg]").Click();
        Assert.Contains("prøveæg", component.Find(".easter-hunt-toast").TextContent);
        Assert.Contains("Log ind", component.Find(".easter-hunt-toast a").TextContent);
        Assert.Empty(component.FindAll(".easter-leaders li"));
        Assert.Equal(0, api.Calls);
    }

    [Fact]
    public async Task Theme_activation_issues_an_egg_without_a_start_button_and_claim_uses_server_values()
    {
        using var api = new HuntApi();
        await using var context = new HuntContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<EasterEggHunt>();
        Assert.Equal(0, api.Calls);
        await component.InvokeAsync(() => component.Instance.SetHuntEnvironment(true));
        Assert.Contains("8 point", component.Find("[data-easter-egg]").GetAttribute("aria-label"));
        await component.Find("[data-easter-egg]").ClickAsync(new());
        Assert.Empty(component.FindAll("[data-easter-egg]"));
        Assert.Contains("+8 point", component.Find(".easter-hunt-toast").TextContent);
        Assert.Contains("8 point", component.Find(".easter-hunt-launcher").TextContent);
        Assert.Equal(1, api.Claims);
        Assert.All(api.Subjects, subject => Assert.Equal(HuntContext.Subject, subject));
        Assert.All(api.RequestBodies, body => Assert.Null(body));
    }

    [Fact]
    public async Task Monthly_board_shows_self_global_and_player_counts_including_zero()
    {
        using var api = new HuntApi();
        await using var context = new HuntContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<EasterEggHunt>();
        await component.InvokeAsync(() => component.Instance.SetHuntEnvironment(true));
        await component.Find("[data-easter-open]").ClickAsync(new());

        Assert.Equal(["common", "rare", "epic", "golden"], component.FindAll(".easter-egg-stats .easter-egg-card")
            .Select(card => card.GetAttribute("data-rarity")));
        Assert.Equal(["0", "1"], component.FindAll(".easter-egg-card[data-rarity=golden] .easter-egg-card-counts dd")
            .Select(count => count.TextContent.Trim()));
        Assert.Equal(["8", "1", "3"], component.FindAll(".easter-month-totals dd").Select(count => count.TextContent.Trim()));
        Assert.Contains("20 point", component.Find(".easter-player-total").TextContent);
        Assert.Contains("1 æg", component.Find(".easter-player-total").TextContent);
        Assert.Equal("1", component.Find(".easter-leaders li:not(.is-me) [data-rarity=golden] dd").TextContent.Trim());
        Assert.Equal("1", component.Find(".easter-leaders li.is-me [data-rarity=epic] dd").TextContent.Trim());
        Assert.Equal("0", component.Find(".easter-leaders li.is-me [data-rarity=golden] dd").TextContent.Trim());
    }

    [Fact]
    public async Task Offline_claim_retains_the_same_egg_for_an_explicit_retry()
    {
        using var api = new HuntApi { FailClaim = true };
        await using var context = new HuntContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<EasterEggHunt>();
        await component.InvokeAsync(() => component.Instance.SetHuntEnvironment(true));
        await component.Find("[data-easter-egg]").ClickAsync(new());
        Assert.Equal(HuntApi.Egg.Id.ToString(), component.Find("[data-easter-egg]").GetAttribute("data-encounter"));
        Assert.Contains("Prøv igen", component.Find(".easter-hunt-toast").TextContent);
        var calls = api.Calls;
        await component.InvokeAsync(() => component.Instance.RefreshEncounter());
        Assert.Equal(calls, api.Calls); // A poll must not replace a potentially already-saved encounter after a lost response.
        api.FailClaim = false;
        await component.Find(".easter-hunt-toast button:not(.easter-toast-close)").ClickAsync(new());
        Assert.Empty(component.FindAll("[data-easter-egg]"));
        Assert.Contains("Dit fund er gemt", component.Find(".easter-hunt-toast").TextContent);
        Assert.Equal(2, api.Claims);
    }

    [Fact]
    public async Task Logout_during_claim_discards_the_late_result_and_preview_never_issues_eggs()
    {
        using var api = new HuntApi { PendingClaim = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var context = new HuntContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<EasterEggHunt>();
        await component.InvokeAsync(() => component.Instance.SetHuntEnvironment(true));
        var claim = component.Find("[data-easter-egg]").ClickAsync(new());
        await api.ClaimStarted.Task;
        await context.Auth.LogoutLocalAsync();
        api.PendingClaim.SetResult(HuntApi.Response(new EasterClaim(HuntApi.Egg.Id, "epic", 8, false, HuntApi.Summary)));
        await claim;
        component.WaitForAssertion(() => Assert.DoesNotContain("8 point", component.Find(".easter-hunt-launcher").TextContent));
        var calls = api.Calls;
        await component.InvokeAsync(() => context.Services.GetRequiredService<ViewAsStudentContext>().EnterCourse("/games"));
        await component.InvokeAsync(() => component.Instance.RefreshEncounter());
        Assert.Equal(calls, api.Calls);
        Assert.Empty(component.FindAll("[data-easter-egg]"));
    }

    [Fact]
    public async Task Deactivating_the_theme_clears_the_egg_and_stops_requests()
    {
        using var api = new HuntApi();
        await using var context = new HuntContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<EasterEggHunt>();
        await component.InvokeAsync(() => component.Instance.SetHuntEnvironment(true));
        await component.InvokeAsync(() => component.Instance.SetHuntEnvironment(false));
        await component.InvokeAsync(() => component.Instance.RefreshEncounter());
        Assert.Equal(1, api.Calls);
        Assert.Empty(component.FindAll("[data-easter-egg]"));
    }

    private sealed class HuntContext : BunitContext
    {
        public const string Subject = "11111111-1111-4111-8111-111111111111";
        public AuthService Auth => Services.GetRequiredService<AuthService>();
        public HuntContext(HttpMessageHandler api, bool guest = false)
        {
            Services.AddOptions();
            Services.AddSingleton<IJSRuntime>(new HuntJs(guest));
            Services.AddSingleton<TokenStore>();
            Services.AddSingleton<AuthService>();
            Services.AddSingleton<ViewAsStudentContext>();
            Services.AddSingleton(new HttpClient(api) { BaseAddress = new("https://lup.example/api/") });
            Services.AddSingleton<EasterHuntClient>();
        }
    }
    private sealed class HuntJs(bool guest) : IJSRuntime, IJSObjectReference
    {
        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) => InvokeAsync<T>(identifier, default, args);
        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken ct, object?[]? args)
        {
            if (identifier == "mercantecAuth.getTokens")
            {
                var token = guest ? null : new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(claims:
                    [new Claim("sub", HuntContext.Subject), new Claim("name", "Testelev")]));
                return ValueTask.FromResult(JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(new
                { access = token, refresh = (string?)null, expiresAt = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds() }))!);
            }
            return ValueTask.FromResult(identifier is "import" or "mount" ? (T)(object)this : default!);
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class HuntApi : HttpMessageHandler
    {
        public static EasterEncounter Egg { get; } = new(Guid.Parse("22222222-2222-4222-8222-222222222222"), "epic", "Episk æg", 8, DateTimeOffset.UtcNow.AddMinutes(10));
        public static EasterHuntSummary Summary { get; } = new("2026-03", "marts 2026", 8, 1, 2, false,
            [
                new(1, "Alma", 20, 1, false) { EggCounts = [new("golden", 1)] },
                new(2, "Lin", 8, 1, true) { EggCounts = [new("epic", 1)] },
            ],
            "februar 2026", [new(1, "Bo", 30, 4, false)])
        {
            EggCounts = [new("epic", 1)],
            GlobalEggs = 3,
            GlobalEggCounts = [new("rare", 1), new("epic", 1), new("golden", 1)],
        };
        public int Calls { get; private set; }
        public int Claims { get; private set; }
        public bool FailClaim { get; set; }
        public List<string> Subjects { get; } = [];
        public List<string?> RequestBodies { get; } = [];
        public TaskCompletionSource<HttpResponseMessage>? PendingClaim { get; init; }
        public TaskCompletionSource ClaimStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public static HttpResponseMessage Response<T>(T body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Subjects.Add(Assert.Single(request.Headers.GetValues(ProfileNameRules.SubjectHeader)));
            RequestBodies.Add(request.Content is null ? null : await request.Content.ReadAsStringAsync(ct));
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get) return Response(Summary);
            if (path == "/api/easter-hunt/encounter") return Response(new EasterSpawn(Egg, DateTimeOffset.UtcNow.AddMinutes(2)));
            Assert.Equal($"/api/easter-hunt/encounters/{Egg.Id:D}/claim", path);
            Claims++;
            ClaimStarted.TrySetResult();
            if (PendingClaim is not null) return await PendingClaim.Task;
            if (FailClaim) throw new HttpRequestException("offline");
            return Response(new EasterClaim(Egg.Id, "epic", 8, false, Summary));
        }
    }
}
