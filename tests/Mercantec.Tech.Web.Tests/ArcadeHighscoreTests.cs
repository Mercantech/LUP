using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.Components;
using Mercantec.Tech.Web.Games;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Tests;

public sealed class ArcadeHighscoreTests
{
    [Fact]
    public async Task Guest_can_play_locally_without_creating_a_ranked_run_or_starting_login()
    {
        using var api = new SnakeApi();
        await using var context = new ArcadeContext(api, guest: true);
        await context.Auth.InitializeAsync();
        var originalUri = context.Services.GetRequiredService<NavigationManager>().Uri;
        var component = context.Render<ArcadeHub>();

        Assert.Null(await component.InvokeAsync(() => component.Instance.BeginRankedRun()));
        Assert.False(await component.InvokeAsync(() => component.Instance.RefreshLeaderboard()));
        Assert.Equal(0, api.Calls);
        Assert.Contains("Log ind", component.Find(".snake-save-area").TextContent);
        Assert.True(component.Find("[data-snake-save]").HasAttribute("hidden"));
        Assert.Equal("0:00", component.Find("[data-snake-time]").TextContent);
        Assert.Equal("0 / 72", component.Find("[data-snake-colors]").TextContent);
        Assert.Equal(originalUri, context.Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task The_player_explicitly_saves_one_owned_run_then_sees_the_server_leaderboards()
    {
        using var api = new SnakeApi();
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();
        var run = await component.InvokeAsync(() => component.Instance.BeginRankedRun());

        Assert.Equal(SnakeApi.Run.Id, run?.Id);
        Assert.Equal(0, api.Finishes);
        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveRankedRun(Guid.NewGuid().ToString(), Replay)));
        Assert.Equal(0, api.Finishes);

        var result = await component.InvokeAsync(() => component.Instance.SaveRankedRun(run!.Id.ToString(), Replay));
        Assert.Equal(SnakeApi.Result, result);
        Assert.Equal(1, api.Finishes);
        Assert.All(api.Subjects, subject => Assert.Equal(ArcadeContext.Subject, subject));
        Assert.Equal(Replay.RulesVersion, api.SubmittedReplay?.RulesVersion);
        Assert.Contains("Lin", component.Find(".snake-highscores").TextContent);
        Assert.Equal(2, component.FindAll(".snake-ranking table").Count);
        Assert.Contains("1:38,0", component.Find(".snake-highscores").TextContent);
        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveRankedRun(run!.Id.ToString(), Replay)));
        Assert.Equal(1, api.Finishes);
    }

    [Fact]
    public async Task A_result_arriving_after_logout_cannot_restore_rankings_or_save_the_old_run()
    {
        using var api = new SnakeApi { PendingFinish = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();
        var run = await component.InvokeAsync(() => component.Instance.BeginRankedRun());
        var save = component.InvokeAsync(() => component.Instance.SaveRankedRun(run!.Id.ToString(), Replay));
        await api.FinishStarted.Task;

        await context.Auth.LogoutLocalAsync();
        api.PendingFinish.SetResult(Response(SnakeApi.Result));
        Assert.Null(await save);
        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll(".snake-ranking table"));
            Assert.Contains("Log ind", component.Find(".snake-save-area").TextContent);
            Assert.True(context.JavaScript.AccountChanges > 0);
        });
        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveRankedRun(run!.Id.ToString(), Replay)));
        Assert.Equal(1, api.Finishes);
    }

    [Fact]
    public async Task A_missing_profile_name_explains_how_to_enable_highscore_without_publishing()
    {
        using var api = new SnakeApi { MissingProfileName = true };
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();
        var run = await component.InvokeAsync(() => component.Instance.BeginRankedRun());

        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveRankedRun(run!.Id.ToString(), Replay)));
        component.WaitForAssertion(() => Assert.Equal("/profile", component.Find(".snake-save-area a").GetAttribute("href")));
        Assert.Contains("profilnavn", component.Find(".snake-ranking-message").TextContent);
        Assert.Empty(component.FindAll(".snake-ranking table"));
    }

    [Fact]
    public async Task The_client_rejects_a_request_for_another_account_before_sending_it()
    {
        using var api = new SnakeApi();
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var client = context.Services.GetRequiredService<ArcadeSnakeClient>();

        await Assert.ThrowsAsync<ArcadeSnakeException>(() => client.BeginAsync(Guid.NewGuid().ToString()));
        Assert.Equal(0, api.Calls);
    }

    private static readonly ArcadeSnakeFinish Replay = new("logo-colors-1", 20, [new(0, "up")]);

    private static HttpResponseMessage Response<T>(T body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

    private sealed class ArcadeContext : BunitContext
    {
        public const string Subject = "11111111-1111-4111-8111-111111111111";
        public ArcadeJavaScript JavaScript { get; }
        public AuthService Auth => Services.GetRequiredService<AuthService>();

        public ArcadeContext(HttpMessageHandler api, bool guest = false)
        {
            JavaScript = new(guest);
            Services.AddOptions();
            Services.AddSingleton<IJSRuntime>(JavaScript);
            Services.AddSingleton<TokenStore>();
            Services.AddSingleton<AuthService>();
            Services.AddSingleton<ViewAsStudentContext>();
            Services.AddSingleton(new HttpClient(api) { BaseAddress = new Uri("https://lup.example/api/") });
            Services.AddSingleton<ArcadeSnakeClient>();
        }
    }

    private sealed class ArcadeJavaScript(bool guest) : IJSRuntime, IJSObjectReference
    {
        public int AccountChanges { get; private set; }

        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) => InvokeAsync<T>(identifier, default, args);

        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken ct, object?[]? args)
        {
            if (identifier == "mercantecAuth.getTokens")
            {
                var token = guest ? null : new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(claims:
                    [new Claim("sub", ArcadeContext.Subject), new Claim("name", "Testelev")]));
                var payload = JsonSerializer.Serialize(new { access = token, refresh = (string?)null,
                    expiresAt = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds() });
                return ValueTask.FromResult(JsonSerializer.Deserialize<T>(payload)!);
            }
            if (identifier is "import" or "mount") return ValueTask.FromResult((T)(object)this);
            if (identifier == "accountChanged") AccountChanges++;
            return ValueTask.FromResult(default(T)!);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class SnakeApi : HttpMessageHandler
    {
        public static readonly ArcadeSnakeStart Run = new(Guid.Parse("22222222-2222-4222-8222-222222222222"), 73,
            "logo-colors-1", DateTimeOffset.UtcNow.AddHours(1));
        public static readonly ArcadeSnakeResult Result = new(690, 98050, true);
        public int Calls { get; private set; }
        public int Finishes { get; private set; }
        public List<string> Subjects { get; } = [];
        public ArcadeSnakeFinish? SubmittedReplay { get; private set; }
        public bool MissingProfileName { get; init; }
        public TaskCompletionSource<HttpResponseMessage>? PendingFinish { get; init; }
        public TaskCompletionSource FinishStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Subjects.Add(Assert.Single(request.Headers.GetValues(ProfileNameRules.SubjectHeader)));
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get && path == "/api/arcade/snake/leaderboard")
            {
                var entry = new ArcadeSnakeEntry(1, "Lin", 690, 98050, true, true);
                return Response(new ArcadeSnakeLeaderboard([entry], [entry]));
            }
            if (request.Method == HttpMethod.Post && path == "/api/arcade/snake/runs") return Response(Run);
            Assert.Equal($"/api/arcade/snake/runs/{Run.Id:D}/finish", path);
            Assert.Equal(HttpMethod.Post, request.Method);
            Finishes++;
            SubmittedReplay = await request.Content!.ReadFromJsonAsync<ArcadeSnakeFinish>(ct);
            FinishStarted.TrySetResult();
            if (PendingFinish is not null) return await PendingFinish.Task;
            if (MissingProfileName) return new(HttpStatusCode.UnprocessableEntity) { Content = JsonContent.Create(new { error = "display_name_required" }) };
            return Response(Result);
        }
    }
}
