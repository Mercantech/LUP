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
using Mercantec.Tech.Web.ProfileNames;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Tests;

public sealed class BirthdayCakeHighscoreTests
{
    private static readonly ArcadeGameFinish Replay = new("birthday-cake-1", 0, [new(0, "drop"), new(0, "drop")]);
    [Fact]
    public async Task Guests_have_a_real_highscore_entry_point_but_never_create_or_publish_runs()
    {
        using var api = new CakeApi(); await using var context = new CakeContext(api, guest: true);
        await context.Auth.InitializeAsync(); var component = context.Render<BirthdayCakeGame>();
        Assert.Contains("Highscore", component.Find("[data-cake-highscores-open]").TextContent);
        Assert.True(component.Find("[data-cake-highscores]").HasAttribute("hidden"));
        Assert.Contains("Log ind", component.Find("[data-cake-highscores]").TextContent);
        Assert.Equal("false", component.Find("[data-arcade-result]").GetAttribute("data-result-authenticated"));
        Assert.Null(await component.InvokeAsync(() => component.Instance.BeginArcadeRun("cake")));
        Assert.False(await component.InvokeAsync(() => component.Instance.RefreshArcadeLeaderboard("cake")));
        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveArcadeRun("cake", CakeApi.Run.Id.ToString(), Replay)));
        Assert.Equal(0, api.Calls);
    }
    [Fact]
    public async Task A_verified_owned_result_is_saved_once_and_displays_other_pupils_and_the_personal_rank()
    {
        using var api = new CakeApi(); await using var context = new CakeContext(api);
        await context.Auth.InitializeAsync(); var component = context.Render<BirthdayCakeGame>();
        var run = await component.InvokeAsync(() => component.Instance.BeginArcadeRun("cake"));
        Assert.NotNull(run);
        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveArcadeRun("cake", Guid.NewGuid().ToString(), Replay)));
        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveArcadeRun("stack", run.Id.ToString(), Replay)));
        var feedback = await component.InvokeAsync(() => component.Instance.SaveArcadeRun("cake", run.Id.ToString(), Replay));
        Assert.True(feedback!.Saved); Assert.Equal(17, feedback.Rank); Assert.Equal(10, feedback.Score); Assert.Equal(1, feedback.Level);
        Assert.Contains("Ada", component.Find("[data-cake-ranking]").TextContent);
        Assert.Contains("6 lag", component.Find("[data-cake-ranking]").TextContent);
        Assert.Contains("#17", component.Find("[data-cake-own-ranking]").TextContent);
        Assert.Equal(Replay.RulesVersion, api.Submitted?.RulesVersion); Assert.Equal(Replay.Steps, api.Submitted?.Steps); Assert.Equal(Replay.Inputs, api.Submitted?.Inputs); Assert.All(api.Subjects, subject => Assert.Equal(CakeContext.Subject, subject));
        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveArcadeRun("cake", run.Id.ToString(), Replay)));
        Assert.Equal(1, api.Finishes);
    }
    [Fact]
    public async Task A_profile_name_can_be_chosen_inline_then_the_same_finished_cake_can_be_retried()
    {
        using var api = new CakeApi { MissingProfileName = true }; await using var context = new CakeContext(api);
        await context.Auth.InitializeAsync(); var component = context.Render<BirthdayCakeGame>();
        var run = await component.InvokeAsync(() => component.Instance.BeginArcadeRun("cake"));
        var first = await component.InvokeAsync(() => component.Instance.SaveArcadeRun("cake", run!.Id.ToString(), Replay));
        Assert.True(first!.NeedsProfileName); Assert.False(first.Saved);
        Assert.False((await component.InvokeAsync(() => component.Instance.SaveArcadeProfileName("cake", "mail@example.dk"))).Saved);
        Assert.Equal(0, api.ProfilePuts);
        var name = await component.InvokeAsync(() => component.Instance.SaveArcadeProfileName("cake", "  Lin  "));
        Assert.True(name.Saved); Assert.Equal("Lin", api.ProfileDisplayName);
        Assert.True((await component.InvokeAsync(() => component.Instance.SaveArcadeRun("cake", run!.Id.ToString(), Replay)))!.Saved);
        Assert.Equal(2, api.Finishes);
    }
    [Fact]
    public async Task A_late_finish_after_logout_cannot_restore_rankings_or_publish_again()
    {
        using var api = new CakeApi { PendingFinish = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var context = new CakeContext(api); await context.Auth.InitializeAsync();
        var component = context.Render<BirthdayCakeGame>();
        await component.InvokeAsync(() => component.Instance.RefreshArcadeLeaderboard("cake"));
        var run = await component.InvokeAsync(() => component.Instance.BeginArcadeRun("cake"));
        var save = component.InvokeAsync(() => component.Instance.SaveArcadeRun("cake", run!.Id.ToString(), Replay));
        await api.FinishStarted.Task; await context.Auth.LogoutLocalAsync(); api.PendingFinish.SetResult(Response(CakeApi.Result));
        Assert.Null(await save);
        component.WaitForAssertion(() => { Assert.Empty(component.FindAll("[data-cake-ranking]")); Assert.True(context.JavaScript.AccountChanges > 0); });
        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveArcadeRun("cake", run!.Id.ToString(), Replay)));
        Assert.Equal(1, api.Finishes);
    }
    [Fact]
    public async Task Student_preview_cannot_publish_the_teachers_previous_cake()
    {
        using var api = new CakeApi(); await using var context = new CakeContext(api);
        await context.Auth.InitializeAsync(); var component = context.Render<BirthdayCakeGame>();
        var run = await component.InvokeAsync(() => component.Instance.BeginArcadeRun("cake"));
        await component.InvokeAsync(() => context.Services.GetRequiredService<ViewAsStudentContext>().EnterCourse("/teacher"));
        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveArcadeRun("cake", run!.Id.ToString(), Replay)));
        Assert.Null(await component.InvokeAsync(() => component.Instance.BeginArcadeRun("cake")));
        Assert.False(await component.InvokeAsync(() => component.Instance.RefreshArcadeLeaderboard("cake")));
        Assert.Contains("Afslut elevvisningen", component.Find("[data-cake-highscores]").TextContent);
        Assert.Equal(0, api.Finishes);
    }
    [Fact]
    public async Task A_confirmed_save_remains_successful_when_the_following_ranking_refresh_fails()
    {
        using var api = new CakeApi { FailLeaderboardAfterFinish = true }; await using var context = new CakeContext(api);
        await context.Auth.InitializeAsync(); var component = context.Render<BirthdayCakeGame>();
        var run = await component.InvokeAsync(() => component.Instance.BeginArcadeRun("cake"));
        var feedback = await component.InvokeAsync(() => component.Instance.SaveArcadeRun("cake", run!.Id.ToString(), Replay));
        Assert.True(feedback!.Saved); Assert.Null(feedback.Rank); Assert.Contains("Ranglisten", feedback.Message);
        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveArcadeRun("cake", run!.Id.ToString(), Replay)));
        Assert.Equal(1, api.Finishes);
    }
    [Fact]
    public async Task A_save_replaces_a_pending_old_ranking_request_without_losing_the_new_table()
    {
        using var api = new CakeApi { PendingLeaderboard = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var context = new CakeContext(api); await context.Auth.InitializeAsync();
        var component = context.Render<BirthdayCakeGame>();
        var old = component.InvokeAsync(() => component.Instance.RefreshArcadeLeaderboard("cake")); await api.LeaderboardStarted.Task;
        var run = await component.InvokeAsync(() => component.Instance.BeginArcadeRun("cake"));
        Assert.True((await component.InvokeAsync(() => component.Instance.SaveArcadeRun("cake", run!.Id.ToString(), Replay)))!.Saved);
        api.PendingLeaderboard.SetResult(Response(new ArcadeGameLeaderboard([]))); Assert.False(await old);
        Assert.Contains("Ada", component.Find("[data-cake-ranking]").TextContent);
    }
    [Fact]
    public async Task An_older_pending_start_cannot_take_ownership_from_a_newer_start()
    {
        using var api = new CakeApi { PendingBegin = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var context = new CakeContext(api); await context.Auth.InitializeAsync();
        var component = context.Render<BirthdayCakeGame>();
        var old = component.InvokeAsync(() => component.Instance.BeginArcadeRun("cake")); await api.BeginStarted.Task;
        var current = await component.InvokeAsync(() => component.Instance.BeginArcadeRun("cake"));
        api.PendingBegin.SetResult(Response(CakeApi.Run with { Id = Guid.NewGuid() })); Assert.Null(await old);
        Assert.True((await component.InvokeAsync(() => component.Instance.SaveArcadeRun("cake", current!.Id.ToString(), Replay)))!.Saved);
    }
    private static HttpResponseMessage Response<T>(T body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
    private sealed class CakeContext : BunitContext
    {
        public const string Subject = "11111111-1111-4111-8111-111111111111";
        public CakeJavaScript JavaScript { get; }
        public AuthService Auth => Services.GetRequiredService<AuthService>();
        public CakeContext(HttpMessageHandler api, bool guest = false)
        {
            JavaScript = new(guest); Services.AddOptions(); Services.AddSingleton<IJSRuntime>(JavaScript);
            Services.AddSingleton<TokenStore>(); Services.AddSingleton<AuthService>(); Services.AddSingleton<ViewAsStudentContext>();
            Services.AddSingleton(new HttpClient(api) { BaseAddress = new Uri("https://lup.example/api/") });
            Services.AddSingleton<ArcadeGamesClient>(); Services.AddSingleton<ProfileNameState>();
        }
    }
    private sealed class CakeJavaScript(bool guest) : IJSRuntime, IJSObjectReference
    {
        public int AccountChanges { get; private set; }
        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) => InvokeAsync<T>(identifier, default, args);
        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken ct, object?[]? args)
        {
            if (identifier == "mercantecAuth.getTokens")
            {
                var token = guest ? null : new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(claims:
                    [new Claim("sub", CakeContext.Subject), new Claim("name", "Testelev")]));
                return ValueTask.FromResult(JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(new { access = token, refresh = (string?)null,
                    expiresAt = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds() }))!);
            }
            if (identifier is "import" or "mount") return ValueTask.FromResult((T)(object)this);
            if (identifier == "accountChanged") AccountChanges++;
            return ValueTask.FromResult(default(T)!);
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class CakeApi : HttpMessageHandler
    {
        public static readonly ArcadeGameStart Run = new(Guid.Parse("22222222-2222-4222-8222-222222222222"), 42, "birthday-cake-1", DateTimeOffset.UtcNow.AddHours(1));
        public static readonly ArcadeGameResult Result = new(10, 0, 1);
        public int Calls { get; private set; }
        public int Finishes { get; private set; }
        public int ProfilePuts { get; private set; }
        public string? ProfileDisplayName { get; private set; }
        public bool MissingProfileName { get; set; }
        public bool FailLeaderboardAfterFinish { get; init; }
        public ArcadeGameFinish? Submitted { get; private set; }
        public List<string> Subjects { get; } = [];
        public TaskCompletionSource<HttpResponseMessage>? PendingFinish { get; init; }
        public TaskCompletionSource<HttpResponseMessage>? PendingLeaderboard { get; init; }
        public TaskCompletionSource<HttpResponseMessage>? PendingBegin { get; init; }
        public TaskCompletionSource FinishStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource LeaderboardStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource BeginStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _rankings, _begins;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++; Subjects.Add(Assert.Single(request.Headers.GetValues(ProfileNameRules.SubjectHeader)));
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/me/profile")
            {
                if (request.Method == HttpMethod.Get) return Response(new ProfileNameDto(ProfileDisplayName));
                ProfilePuts++; ProfileDisplayName = (await request.Content!.ReadFromJsonAsync<UpdateProfileNameRequest>(ct))!.DisplayName;
                MissingProfileName = false; return Response(new ProfileNameDto(ProfileDisplayName));
            }
            if (path == "/api/arcade/cake/leaderboard")
            {
                _rankings++; LeaderboardStarted.TrySetResult();
                if (_rankings == 1 && PendingLeaderboard is not null) return await PendingLeaderboard.Task;
                if (FailLeaderboardAfterFinish && Finishes > 0) return new(HttpStatusCode.ServiceUnavailable);
                return Response(new ArcadeGameLeaderboard([new(1, "Ada", 200, 30000, 6, false)], new(17, "Lin", 10, 0, 1, true)));
            }
            if (path == "/api/arcade/cake/runs")
            {
                _begins++; BeginStarted.TrySetResult();
                if (_begins == 1 && PendingBegin is not null) return await PendingBegin.Task;
                return Response(Run);
            }
            Assert.Equal($"/api/arcade/cake/runs/{Run.Id:D}/finish", path); Assert.Equal(HttpMethod.Post, request.Method);
            Finishes++; Submitted = await request.Content!.ReadFromJsonAsync<ArcadeGameFinish>(ct); FinishStarted.TrySetResult();
            if (PendingFinish is not null) return await PendingFinish.Task;
            if (MissingProfileName) return new(HttpStatusCode.UnprocessableEntity) { Content = JsonContent.Create(new { error = "display_name_required" }) };
            return Response(Result);
        }
    }
}
