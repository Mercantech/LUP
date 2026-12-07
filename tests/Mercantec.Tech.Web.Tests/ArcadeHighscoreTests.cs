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
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Tests;

public sealed class ArcadeHighscoreTests
{
    [Fact]
    public async Task The_cabinets_open_three_named_games_with_separate_controls_and_Snake_highscore()
    {
        using var api = new SnakeApi();
        await using var context = new ArcadeContext(api, guest: true);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();

        var cabinets = component.FindAll("button[data-arcade-game]");
        Assert.Equal(new[] { "snake", "stack", "breaker" }, cabinets.Select(card => card.GetAttribute("data-arcade-game")));
        Assert.Equal(new[] { "Spil Snake", "Spil Logo Stack", "Spil Pixel Breaker" }, cabinets.Select(card => card.GetAttribute("aria-label")));
        Assert.All(cabinets, card => Assert.Equal("button", card.GetAttribute("type")));

        var views = component.FindAll("section[data-arcade-play]");
        Assert.Equal(3, views.Count);
        Assert.All(views, view =>
        {
            Assert.True(view.HasAttribute("hidden"));
            Assert.Equal(2, view.QuerySelectorAll("button[data-arcade-back]").Length);
            Assert.Single(view.QuerySelectorAll("[data-arcade-result]"));
        });
        foreach (var game in new[] { "snake", "stack", "breaker" })
        {
            var board = component.Find($"[data-arcade-play='{game}'] canvas[data-{game}-board]");
            Assert.Equal("0", board.GetAttribute("tabindex"));
            Assert.False(string.IsNullOrWhiteSpace(board.GetAttribute("aria-label")));
        }

        Assert.Equal(5, component.FindAll("button[data-stack-action]").Count);
        Assert.Equal(3, component.FindAll("button[data-breaker-action]").Count);
        Assert.Equal("L", component.Find("[data-stack-next]").TextContent);
        Assert.Equal("3", component.Find("[data-breaker-lives]").TextContent);
        Assert.Equal("Start spil", component.Find("[data-stack-start]").TextContent);
        Assert.Equal("Start spil", component.Find("[data-breaker-start]").TextContent);
        Assert.Equal("Send bold", component.Find("[data-breaker-action='launch']").TextContent);
        Assert.Equal("Snake-highscore", component.Find("[data-snake-highscores] summary").TextContent);
        Assert.Contains("Lokal rekord", component.Find("[data-arcade-play='stack']").TextContent);
        Assert.Contains("Lokal rekord", component.Find("[data-arcade-play='breaker']").TextContent);
        Assert.Equal(0, api.Calls);
    }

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
    public async Task An_owned_completed_run_is_published_once_then_shows_the_server_leaderboards()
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
        AssertSaved(SnakeApi.Result, result);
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

        var failure = await component.InvokeAsync(() => component.Instance.SaveRankedRun(run!.Id.ToString(), Replay));
        Assert.False(failure!.Saved);
        Assert.True(failure.NeedsProfileName);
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

    [Theory]
    [InlineData("stack")]
    [InlineData("breaker")]
    public async Task Guests_see_finish_actions_but_never_create_or_publish_a_shared_run(string game)
    {
        using var api = new ArcadeApi();
        await using var context = new ArcadeContext(api, guest: true);
        await context.Auth.InitializeAsync();
        var uri = context.Services.GetRequiredService<NavigationManager>().Uri;
        var component = context.Render<ArcadeHub>();

        Assert.Null(await component.InvokeAsync(() => component.Instance.BeginArcadeRun(game)));
        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveArcadeRun(game, ArcadeApi.Run(game).Id.ToString(), GameReplay(game))));
        Assert.False(await component.InvokeAsync(() => component.Instance.RefreshArcadeLeaderboard(game)));
        Assert.True(component.Find($"[data-{game}-save]").HasAttribute("hidden"));
        Assert.Contains("Log ind", component.Find($"[data-arcade-play='{game}'] .arcade-save-area").TextContent);
        Assert.Contains("Top 10", component.Find($"[data-{game}-highscores]").TextContent);
        Assert.Equal(0, api.Calls);
        Assert.Equal(uri, context.Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task Stack_and_Breaker_keep_separate_runs_and_publish_each_result_independently()
    {
        using var api = new ArcadeApi();
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();
        var stack = await component.InvokeAsync(() => component.Instance.BeginArcadeRun("stack"));
        var breaker = await component.InvokeAsync(() => component.Instance.BeginArcadeRun("breaker"));

        Assert.Equal(0, api.Finishes);
        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveArcadeRun("stack", breaker!.Id.ToString(), GameReplay("stack"))));
        AssertSaved(ArcadeApi.Result("stack"), await component.InvokeAsync(() => component.Instance.SaveArcadeRun("stack", stack!.Id.ToString(), GameReplay("stack"))));
        Assert.Equal(1, api.Finishes);
        Assert.Contains("Mika", component.Find("[data-stack-highscores]").TextContent);
        Assert.Contains("Niveau 3", component.Find("[data-stack-highscores]").TextContent);
        Assert.Empty(component.FindAll("[data-breaker-highscores] table"));

        AssertSaved(ArcadeApi.Result("breaker"), await component.InvokeAsync(() => component.Instance.SaveArcadeRun("breaker", breaker!.Id.ToString(), GameReplay("breaker"))));
        Assert.Contains("Noor", component.Find("[data-breaker-highscores]").TextContent);
        Assert.Equal(2, api.Finishes);
        Assert.All(api.Subjects, subject => Assert.Equal(ArcadeContext.Subject, subject));
        Assert.Equal(new[] { "stack", "breaker" }, api.Submitted.Select(item => item.Game));
        Assert.Equal(GameReplay("breaker").Inputs[0], api.Submitted[1].Replay.Inputs[0]);
        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveArcadeRun("stack", stack!.Id.ToString(), GameReplay("stack"))));
        Assert.Equal(2, api.Finishes);
    }

    [Theory]
    [InlineData("stack")]
    [InlineData("breaker")]
    public async Task A_newer_start_owns_the_game_even_if_the_previous_start_arrives_late(string game)
    {
        using var api = new ArcadeApi { PendingGame = game, PendingBegin = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();
        var oldStart = component.InvokeAsync(() => component.Instance.BeginArcadeRun(game));
        await api.BeginStarted.Task;
        var newStart = await component.InvokeAsync(() => component.Instance.BeginArcadeRun(game));
        api.PendingBegin.SetResult(Response(ArcadeApi.Run(game) with { Id = Guid.NewGuid() }));

        Assert.Null(await oldStart);
        AssertSaved(ArcadeApi.Result(game), await component.InvokeAsync(() => component.Instance.SaveArcadeRun(game, newStart!.Id.ToString(), GameReplay(game))));
        Assert.Equal(1, api.Finishes);
    }

    [Theory]
    [InlineData("stack")]
    [InlineData("breaker")]
    public async Task Logging_out_during_a_save_clears_all_game_rankings_and_rejects_the_late_result(string game)
    {
        using var api = new ArcadeApi { PendingGame = game, PendingFinish = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();
        await component.InvokeAsync(() => component.Instance.RefreshArcadeLeaderboard("stack"));
        await component.InvokeAsync(() => component.Instance.RefreshArcadeLeaderboard("breaker"));
        var run = await component.InvokeAsync(() => component.Instance.BeginArcadeRun(game));
        var save = component.InvokeAsync(() => component.Instance.SaveArcadeRun(game, run!.Id.ToString(), GameReplay(game)));
        await api.FinishStarted.Task;

        await context.Auth.LogoutLocalAsync();
        api.PendingFinish.SetResult(Response(ArcadeApi.Result(game)));
        Assert.Null(await save);
        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll(".arcade-game-highscores table"));
            Assert.Contains("Log ind", component.Find($"[data-arcade-play='{game}'] .arcade-save-area").TextContent);
            Assert.True(context.JavaScript.AccountChanges > 0);
        });
        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveArcadeRun(game, run!.Id.ToString(), GameReplay(game))));
        Assert.Equal(1, api.Finishes);
    }

    [Fact]
    public async Task Student_preview_cannot_publish_either_of_the_owners_previous_runs()
    {
        using var api = new ArcadeApi();
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();
        var stack = await component.InvokeAsync(() => component.Instance.BeginArcadeRun("stack"));
        var breaker = await component.InvokeAsync(() => component.Instance.BeginArcadeRun("breaker"));
        await component.InvokeAsync(() => context.Services.GetRequiredService<ViewAsStudentContext>().EnterCourse("/teacher"));

        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveArcadeRun("stack", stack!.Id.ToString(), GameReplay("stack"))));
        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveArcadeRun("breaker", breaker!.Id.ToString(), GameReplay("breaker"))));
        Assert.Null(await component.InvokeAsync(() => component.Instance.BeginArcadeRun("stack")));
        Assert.False(await component.InvokeAsync(() => component.Instance.RefreshArcadeLeaderboard("breaker")));
        Assert.Equal(0, api.Finishes);
        Assert.Contains("Afslut elevvisningen", component.Find("[data-stack-highscores]").TextContent);
    }

    [Fact]
    public async Task A_save_refreshes_the_ranking_even_when_an_older_ranking_request_is_still_pending()
    {
        using var api = new ArcadeApi { PendingGame = "stack", PendingLeaderboard = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();
        var oldRanking = component.InvokeAsync(() => component.Instance.RefreshArcadeLeaderboard("stack"));
        await api.LeaderboardStarted.Task;
        var run = await component.InvokeAsync(() => component.Instance.BeginArcadeRun("stack"));

        Assert.NotNull(await component.InvokeAsync(() => component.Instance.SaveArcadeRun("stack", run!.Id.ToString(), GameReplay("stack"))));
        Assert.Contains("Mika", component.Find("[data-stack-highscores]").TextContent);
        api.PendingLeaderboard.SetResult(Response(new ArcadeGameLeaderboard([])));
        Assert.False(await oldRanking);
        Assert.Contains("Mika", component.Find("[data-stack-highscores]").TextContent);
    }

    [Theory]
    [InlineData("stack")]
    [InlineData("breaker")]
    public async Task Each_game_explains_a_missing_profile_name_without_losing_the_retryable_run(string game)
    {
        using var api = new ArcadeApi { MissingProfileName = true };
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();
        var run = await component.InvokeAsync(() => component.Instance.BeginArcadeRun(game));

        var failure = await component.InvokeAsync(() => component.Instance.SaveArcadeRun(game, run!.Id.ToString(), GameReplay(game)));
        Assert.False(failure!.Saved);
        Assert.True(failure.NeedsProfileName);
        Assert.Equal("/profile", component.Find($"[data-arcade-play='{game}'] .arcade-save-area a").GetAttribute("href"));
        Assert.Contains("profilnavn", component.Find($"[data-{game}-highscores] .snake-ranking-message").TextContent);
        Assert.Empty(component.FindAll($"[data-{game}-highscores] table"));
        api.MissingProfileName = false;
        Assert.NotNull(await component.InvokeAsync(() => component.Instance.SaveArcadeRun(game, run!.Id.ToString(), GameReplay(game))));
    }

    [Fact]
    public async Task The_shared_client_checks_game_and_owner_before_sending_and_owner_again_after_response()
    {
        using var api = new ArcadeApi { PendingGame = "stack", PendingBegin = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var client = context.Services.GetRequiredService<ArcadeGamesClient>();

        await Assert.ThrowsAsync<ArcadeGamesException>(() => client.BeginAsync("stack", Guid.NewGuid().ToString()));
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = client.BeginAsync("../snake", ArcadeContext.Subject); });
        Assert.Equal(0, api.Calls);

        var begin = client.BeginAsync("stack", ArcadeContext.Subject);
        await api.BeginStarted.Task;
        await context.Auth.LogoutLocalAsync();
        api.PendingBegin.SetResult(Response(ArcadeApi.Run("stack")));
        await Assert.ThrowsAsync<ArcadeGamesException>(() => begin);
    }

    [Fact]
    public async Task Each_game_has_a_named_finish_screen_with_profile_form_and_three_exit_actions()
    {
        using var api = new ArcadeApi();
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();
        foreach (var game in new[] { "snake", "stack", "breaker" })
        {
            var view = component.Find($"[data-arcade-play='{game}']");
            var result = view.QuerySelector("[data-arcade-result]")!;
            Assert.True(result.HasAttribute("hidden"));
            Assert.Equal("true", result.GetAttribute("data-result-authenticated"));
            Assert.Equal("region", result.GetAttribute("role"));
            Assert.Equal("arcade-" + game + "-result-title", result.GetAttribute("aria-labelledby"));
            Assert.Single(result.QuerySelectorAll("[data-result-again]"));
            Assert.Single(result.QuerySelectorAll("[data-result-highscores]"));
            Assert.Single(result.QuerySelectorAll("[data-arcade-back]"));
            Assert.True(result.QuerySelector("[data-result-profile-form]")!.HasAttribute("hidden"));
            Assert.Equal(ProfileNameRules.MaxLength.ToString(), result.QuerySelector("[data-result-profile-name]")!.GetAttribute("maxlength"));
            Assert.Contains("automatisk", view.QuerySelector(".arcade-autosave-notice")!.TextContent);
        }
        Assert.Equal("false", component.Find("[data-arcade-sound]").GetAttribute("aria-pressed"));
        Assert.Equal(0, api.Calls);
    }

    [Theory]
    [InlineData("stack")]
    [InlineData("breaker")]
    public async Task Saved_feedback_and_the_board_include_the_pupils_personal_rank_outside_top_ten(string game)
    {
        using var api = new ArcadeApi { OutsideTopTen = true };
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();
        var run = await component.InvokeAsync(() => component.Instance.BeginArcadeRun(game));
        var result = await component.InvokeAsync(() => component.Instance.SaveArcadeRun(game, run!.Id.ToString(), GameReplay(game)));
        Assert.True(result!.Saved);
        Assert.Equal(17, result.Rank);
        Assert.Contains("#17", component.Find($"[data-{game}-highscores] .arcade-own-ranking").TextContent);
        Assert.Single(component.FindAll($"[data-{game}-highscores] tbody tr"));
        Assert.Contains("rank-1", component.Find($"[data-{game}-highscores] tbody tr").ClassList);
    }

    [Fact]
    public async Task A_confirmed_first_personal_score_is_a_record_but_an_equal_later_run_is_not()
    {
        using var api = new ArcadeApi { EmptyBeforeFinish = true };
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();
        await component.InvokeAsync(() => component.Instance.RefreshArcadeLeaderboard("stack"));
        var first = await component.InvokeAsync(() => component.Instance.BeginArcadeRun("stack"));
        var firstResult = await component.InvokeAsync(() => component.Instance.SaveArcadeRun("stack", first!.Id.ToString(), GameReplay("stack")));
        Assert.True(firstResult!.NewBest);
        var second = await component.InvokeAsync(() => component.Instance.BeginArcadeRun("stack"));
        var secondResult = await component.InvokeAsync(() => component.Instance.SaveArcadeRun("stack", second!.Id.ToString(), GameReplay("stack")));
        Assert.True(secondResult!.Saved);
        Assert.False(secondResult.NewBest);
    }

    [Theory]
    [InlineData("stack")]
    [InlineData("breaker")]
    public async Task A_successful_finish_is_still_saved_when_the_following_ranking_refresh_fails(string game)
    {
        using var api = new ArcadeApi { FailLeaderboardAfterFinish = true };
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();
        var run = await component.InvokeAsync(() => component.Instance.BeginArcadeRun(game));
        var result = await component.InvokeAsync(() => component.Instance.SaveArcadeRun(game, run!.Id.ToString(), GameReplay(game)));
        Assert.True(result!.Saved);
        Assert.Null(result.Rank);
        Assert.False(result.NewBest);
        Assert.Contains("gemt", result.Message);
        Assert.Contains("Ranglisten", result.Message);
        Assert.Null(await component.InvokeAsync(() => component.Instance.SaveArcadeRun(game, run!.Id.ToString(), GameReplay(game))));
        Assert.Equal(1, api.Finishes);
    }

    [Fact]
    public async Task Snake_keeps_a_confirmed_save_when_its_ranking_refresh_fails()
    {
        using var api = new SnakeApi { FailLeaderboardAfterFinish = true };
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();
        var run = await component.InvokeAsync(() => component.Instance.BeginRankedRun());
        var result = await component.InvokeAsync(() => component.Instance.SaveRankedRun(run!.Id.ToString(), Replay));
        Assert.True(result!.Saved);
        Assert.Null(result.Rank);
        Assert.Equal(1, api.Finishes);
    }

    [Theory]
    [InlineData("stack")]
    [InlineData("breaker")]
    public async Task Inline_profile_name_unblocks_the_same_finished_run_for_retry(string game)
    {
        using var api = new ArcadeApi { MissingProfileName = true };
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();
        var run = await component.InvokeAsync(() => component.Instance.BeginArcadeRun(game));
        var rejected = await component.InvokeAsync(() => component.Instance.SaveArcadeRun(game, run!.Id.ToString(), GameReplay(game)));
        Assert.True(rejected!.NeedsProfileName);
        var name = await component.InvokeAsync(() => component.Instance.SaveArcadeProfileName(game, "  Mika  "));
        Assert.True(name.Saved);
        Assert.Equal("Mika", api.ProfileDisplayName);
        Assert.Equal(1, api.ProfilePuts);
        Assert.True((await component.InvokeAsync(() => component.Instance.SaveArcadeRun(game, run!.Id.ToString(), GameReplay(game))))!.Saved);
        Assert.Equal(2, api.Finishes);
    }

    [Fact]
    public async Task Inline_profile_names_cannot_edit_other_accounts_or_publish_a_late_result_after_logout()
    {
        using var api = new ArcadeApi { PendingProfile = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var context = new ArcadeContext(api);
        await context.Auth.InitializeAsync();
        var component = context.Render<ArcadeHub>();
        Assert.False((await component.InvokeAsync(() => component.Instance.SaveArcadeProfileName("stack", "Mika"))).Saved);
        await component.InvokeAsync(() => component.Instance.BeginArcadeRun("stack"));
        Assert.False((await component.InvokeAsync(() => component.Instance.SaveArcadeProfileName("../stack", "Mika"))).Saved);
        Assert.False((await component.InvokeAsync(() => component.Instance.SaveArcadeProfileName("stack", "mail@example.dk"))).Saved);
        Assert.Equal(0, api.ProfilePuts);
        var save = component.InvokeAsync(() => component.Instance.SaveArcadeProfileName("stack", "Mika"));
        await api.ProfileStarted.Task;
        await context.Auth.LogoutLocalAsync();
        api.PendingProfile.SetResult(Response(new ProfileNameDto("Mika")));
        Assert.False((await save).Saved);
        Assert.Equal(0, api.Finishes);
    }

    [Fact]
    public async Task An_initial_arcade_hash_opens_once_and_score_renders_do_not_reopen_the_hub()
    {
        using var api = new SnakeApi();
        await using var context = new ArcadeContext(api, guest: true);
        await context.Auth.InitializeAsync();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("/games#lup-arcade");
        var component = context.Render<ArcadeHub>();
        component.WaitForAssertion(() => Assert.Equal(1, context.JavaScript.OpensFromLink));
        component.Render();
        component.Render();
        Assert.Equal(1, context.JavaScript.OpensFromLink);
        Assert.Equal(0, api.Calls);
    }

    [Fact]
    public async Task Navigating_to_the_arcade_hash_opens_once_per_explicit_link_and_unsubscribes_on_disposal()
    {
        using var api = new SnakeApi();
        await using var context = new ArcadeContext(api, guest: true);
        await context.Auth.InitializeAsync();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        var component = context.Render<ArcadeHub>();
        Assert.Equal(0, context.JavaScript.OpensFromLink);
        await component.InvokeAsync(() => navigation.NavigateTo("/games#lup-arcade"));
        component.WaitForAssertion(() => Assert.Equal(1, context.JavaScript.OpensFromLink));
        await component.InvokeAsync(() => navigation.NavigateTo("/games#another-section"));
        Assert.Equal(1, context.JavaScript.OpensFromLink);
        await component.InvokeAsync(() => navigation.NavigateTo("/games#lup-arcade"));
        component.WaitForAssertion(() => Assert.Equal(2, context.JavaScript.OpensFromLink));
        await component.InvokeAsync(() => component.Instance.DisposeAsync().AsTask());
        await component.InvokeAsync(() => navigation.NavigateTo("/games#another-section"));
        await component.InvokeAsync(() => navigation.NavigateTo("/games#lup-arcade"));
        Assert.Equal(2, context.JavaScript.OpensFromLink);
    }

    private static void AssertSaved(ArcadeGameResult expected, ArcadeSaveFeedback? actual)
    {
        Assert.NotNull(actual);
        Assert.True(actual.Saved);
        Assert.Equal(expected.Score, actual.Score);
        Assert.Equal(expected.DurationMs, actual.DurationMs);
        Assert.Equal(expected.Level, actual.Level);
        Assert.False(actual.NeedsProfileName);
    }

    private static void AssertSaved(ArcadeSnakeResult expected, ArcadeSaveFeedback? actual)
    {
        Assert.NotNull(actual);
        Assert.True(actual.Saved);
        Assert.Equal(expected.Score, actual.Score);
        Assert.Equal(expected.DurationMs, actual.DurationMs);
        Assert.False(actual.NeedsProfileName);
    }

    private static ArcadeGameFinish GameReplay(string game) => game == "stack"
        ? new("logo-stack-1", 20, [new(0, "drop")])
        : new("pixel-breaker-1", 20, [new(0, "launch"), new(1, "paddle", 320)]);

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
            Services.AddSingleton<ArcadeGamesClient>();
            Services.AddSingleton<ProfileNameState>();
        }
    }

    private sealed class ArcadeJavaScript(bool guest) : IJSRuntime, IJSObjectReference
    {
        public int AccountChanges { get; private set; }
        public int OpensFromLink { get; private set; }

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
            if (identifier == "openFromLink") OpensFromLink++;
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
        public bool MissingProfileName { get; set; }
        public bool FailLeaderboardAfterFinish { get; init; }
        public TaskCompletionSource<HttpResponseMessage>? PendingFinish { get; init; }
        public TaskCompletionSource FinishStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Subjects.Add(Assert.Single(request.Headers.GetValues(ProfileNameRules.SubjectHeader)));
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get && path == "/api/arcade/snake/leaderboard")
            {
                if (FailLeaderboardAfterFinish && Finishes > 0) return new(HttpStatusCode.ServiceUnavailable);
                var entry = new ArcadeSnakeEntry(1, "Lin", 690, 98050, true, true);
                return Response(new ArcadeSnakeLeaderboard([entry], [entry], entry));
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

    private sealed class ArcadeApi : HttpMessageHandler
    {
        public static ArcadeGameStart Run(string game) => new(game == "stack"
            ? Guid.Parse("33333333-3333-4333-8333-333333333333")
            : Guid.Parse("44444444-4444-4444-8444-444444444444"), 73,
            game == "stack" ? "logo-stack-1" : "pixel-breaker-1", DateTimeOffset.UtcNow.AddHours(1));
        public static ArcadeGameResult Result(string game) => new(game == "stack" ? 850 : 720, 98050, 3);
        public int Calls { get; private set; }
        public int Finishes { get; private set; }
        public List<string> Subjects { get; } = [];
        public List<(string Game, ArcadeGameFinish Replay)> Submitted { get; } = [];
        public bool MissingProfileName { get; set; }
        public bool OutsideTopTen { get; init; }
        public bool EmptyBeforeFinish { get; init; }
        public bool FailLeaderboardAfterFinish { get; init; }
        public int ProfilePuts { get; private set; }
        public string? ProfileDisplayName { get; private set; }
        public TaskCompletionSource<HttpResponseMessage>? PendingProfile { get; init; }
        public TaskCompletionSource ProfileStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string? PendingGame { get; init; }
        public TaskCompletionSource<HttpResponseMessage>? PendingBegin { get; init; }
        public TaskCompletionSource<HttpResponseMessage>? PendingFinish { get; init; }
        public TaskCompletionSource<HttpResponseMessage>? PendingLeaderboard { get; init; }
        public TaskCompletionSource BeginStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource FinishStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource LeaderboardStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Dictionary<string, int> _begins = [];
        private readonly Dictionary<string, int> _rankings = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Subjects.Add(Assert.Single(request.Headers.GetValues(ProfileNameRules.SubjectHeader)));
            if (request.RequestUri!.AbsolutePath == "/api/me/profile")
            {
                if (request.Method == HttpMethod.Get) return Response(new ProfileNameDto(ProfileDisplayName));
                Assert.Equal(HttpMethod.Put, request.Method);
                ProfilePuts++;
                var update = await request.Content!.ReadFromJsonAsync<UpdateProfileNameRequest>(ct);
                ProfileStarted.TrySetResult();
                if (PendingProfile is not null) return await PendingProfile.Task;
                ProfileDisplayName = update!.DisplayName;
                MissingProfileName = false;
                return Response(new ProfileNameDto(ProfileDisplayName));
            }
            var parts = request.RequestUri!.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal("api", parts[0]);
            Assert.Equal("arcade", parts[1]);
            var game = parts[2];
            Assert.Contains(game, new[] { "stack", "breaker" });
            if (request.Method == HttpMethod.Get && parts[3] == "leaderboard")
            {
                _rankings[game] = _rankings.GetValueOrDefault(game) + 1;
                LeaderboardStarted.TrySetResult();
                if (PendingGame == game && _rankings[game] == 1 && PendingLeaderboard is not null) return await PendingLeaderboard.Task;
                if (FailLeaderboardAfterFinish && Finishes > 0) return new(HttpStatusCode.ServiceUnavailable);
                if (EmptyBeforeFinish && Finishes == 0) return Response(new ArcadeGameLeaderboard([]));
                var result = Result(game);
                var own = new ArcadeGameEntry(OutsideTopTen ? 17 : 1, game == "stack" ? "Mika" : "Noor", result.Score, result.DurationMs, result.Level, true);
                return Response(new ArcadeGameLeaderboard(OutsideTopTen ? [new(1, "Ada", 2000, 100000, 4, false)] : [own], own));
            }
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("runs", parts[3]);
            if (parts.Length == 4)
            {
                _begins[game] = _begins.GetValueOrDefault(game) + 1;
                BeginStarted.TrySetResult();
                if (PendingGame == game && _begins[game] == 1 && PendingBegin is not null) return await PendingBegin.Task;
                return Response(Run(game));
            }
            Assert.Equal(Run(game).Id.ToString(), parts[4]);
            Assert.Equal("finish", parts[5]);
            Finishes++;
            Submitted.Add((game, (await request.Content!.ReadFromJsonAsync<ArcadeGameFinish>(ct))!));
            FinishStarted.TrySetResult();
            if (PendingGame == game && PendingFinish is not null) return await PendingFinish.Task;
            if (MissingProfileName) return new(HttpStatusCode.UnprocessableEntity) { Content = JsonContent.Create(new { error = "display_name_required" }) };
            return Response(Result(game));
        }
    }
}
