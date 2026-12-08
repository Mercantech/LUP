using Bunit;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.Games;
using Mercantec.Tech.Web.ProfileNames;
using Mercantec.Tech.Web.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Tests;

public sealed class BirthdayCakeGameTests
{
    [Fact]
    public async Task The_launcher_targets_an_accessible_closed_game_dialog_with_deliberate_start_controls()
    {
        await using var context = new BunitContext();
        var javascript = new CakeJavaScript();
        context.Services.AddOptions();
        context.Services.AddSingleton<IJSRuntime>(javascript);
        context.Services.AddSingleton<TokenStore>();
        context.Services.AddSingleton<AuthService>();
        context.Services.AddSingleton<ViewAsStudentContext>();
        context.Services.AddSingleton(new HttpClient { BaseAddress = new Uri("https://lup.example/api/") });
        context.Services.AddSingleton<ArcadeGamesClient>();
        context.Services.AddSingleton<ProfileNameState>();
        var component = context.Render<BirthdayCakeGame>();
        var launcher = component.Find("[data-cake-open]");
        Assert.Contains("birthday-launcher", launcher.ClassList);
        Assert.Contains("seasonal-launcher", launcher.ClassList);
        Assert.Equal("button", launcher.GetAttribute("type"));
        Assert.Equal("dialog", launcher.GetAttribute("aria-haspopup"));
        Assert.False(launcher.HasAttribute("disabled"));
        Assert.Equal("false", launcher.GetAttribute("aria-busy"));
        var dialog = component.Find("dialog[data-cake-dialog]");
        Assert.Equal(dialog.Id, launcher.GetAttribute("aria-controls"));
        Assert.False(dialog.HasAttribute("open"));
        Assert.Equal("birthday-cake-title", dialog.GetAttribute("aria-labelledby"));
        Assert.Equal("0", component.Find("[data-cake-board]").GetAttribute("tabindex"));
        Assert.True(component.Find("[data-cake-drop]").HasAttribute("disabled"));
        Assert.True(component.Find("[data-cake-pause]").HasAttribute("disabled"));
        Assert.Equal("Start spillet", component.Find("[data-cake-start]").TextContent);
        Assert.Equal("0", component.Find("[data-cake-score]").TextContent);
        Assert.Contains("Escape", component.Find("#cake-instructions").TextContent);
        Assert.Contains("Luk Kagekaos", component.Find("[data-cake-close]").GetAttribute("aria-label"));
        Assert.Equal(new[] { "import", "mount" }, javascript.Calls);
    }

    [Fact]
    public async Task Disposal_releases_the_game_controller_and_both_module_references_only_once()
    {
        await using var context = new BunitContext();
        var javascript = new CakeJavaScript();
        context.Services.AddOptions();
        context.Services.AddSingleton<IJSRuntime>(javascript);
        context.Services.AddSingleton<TokenStore>();
        context.Services.AddSingleton<AuthService>();
        context.Services.AddSingleton<ViewAsStudentContext>();
        context.Services.AddSingleton(new HttpClient { BaseAddress = new Uri("https://lup.example/api/") });
        context.Services.AddSingleton<ArcadeGamesClient>();
        context.Services.AddSingleton<ProfileNameState>();
        var component = context.Render<BirthdayCakeGame>();
        await component.InvokeAsync(() => component.Instance.DisposeAsync().AsTask());
        await component.InvokeAsync(() => component.Instance.DisposeAsync().AsTask());
        Assert.Equal(1, javascript.Calls.Count(call => call == "dispose"));
        Assert.Equal(2, javascript.ReferencesDisposed);
    }

    [Fact]
    public async Task The_first_click_is_unavailable_until_the_delayed_game_controller_is_ready()
    {
        await using var context = new BunitContext();
        var pendingMount = new TaskCompletionSource<IJSObjectReference>(TaskCreationOptions.RunContinuationsAsynchronously);
        var javascript = new CakeJavaScript { PendingMount = pendingMount };
        context.Services.AddOptions();
        context.Services.AddSingleton<IJSRuntime>(javascript);
        context.Services.AddSingleton<TokenStore>();
        context.Services.AddSingleton<AuthService>();
        context.Services.AddSingleton<ViewAsStudentContext>();
        context.Services.AddSingleton(new HttpClient { BaseAddress = new Uri("https://lup.example/api/") });
        context.Services.AddSingleton<ArcadeGamesClient>();
        context.Services.AddSingleton<ProfileNameState>();
        var component = context.Render<BirthdayCakeGame>();
        component.WaitForAssertion(() => Assert.Contains("mount", javascript.Calls));
        Assert.True(component.Find("[data-cake-open]").HasAttribute("disabled"));
        Assert.Equal("true", component.Find("[data-cake-open]").GetAttribute("aria-busy"));
        Assert.Contains("Klargør Kagekaos", component.Find("[data-cake-open]").TextContent);

        await component.InvokeAsync(() => pendingMount.SetResult(javascript));
        component.WaitForAssertion(() =>
        {
            Assert.False(component.Find("[data-cake-open]").HasAttribute("disabled"));
            Assert.Equal("false", component.Find("[data-cake-open]").GetAttribute("aria-busy"));
            Assert.Contains("Åbn Kagekaos", component.Find("[data-cake-open]").TextContent);
        });
    }

    [Fact]
    public async Task Disposing_during_mount_never_enables_a_detached_launcher_and_disposes_the_late_controller()
    {
        await using var context = new BunitContext();
        var pendingMount = new TaskCompletionSource<IJSObjectReference>(TaskCreationOptions.RunContinuationsAsynchronously);
        var javascript = new CakeJavaScript { PendingMount = pendingMount };
        context.Services.AddOptions();
        context.Services.AddSingleton<IJSRuntime>(javascript);
        context.Services.AddSingleton<TokenStore>();
        context.Services.AddSingleton<AuthService>();
        context.Services.AddSingleton<ViewAsStudentContext>();
        context.Services.AddSingleton(new HttpClient { BaseAddress = new Uri("https://lup.example/api/") });
        context.Services.AddSingleton<ArcadeGamesClient>();
        context.Services.AddSingleton<ProfileNameState>();
        var component = context.Render<BirthdayCakeGame>();
        component.WaitForAssertion(() => Assert.Contains("mount", javascript.Calls));
        await component.InvokeAsync(() => component.Instance.DisposeAsync().AsTask());
        await component.InvokeAsync(() => pendingMount.SetResult(javascript));
        component.WaitForAssertion(() => Assert.Equal(1, javascript.Calls.Count(call => call == "dispose")));
        Assert.True(component.Find("[data-cake-open]").HasAttribute("disabled"));
        Assert.Equal(2, javascript.ReferencesDisposed);
    }

    private sealed class CakeJavaScript : IJSRuntime, IJSObjectReference
    {
        public List<string> Calls { get; } = [];
        public int ReferencesDisposed { get; private set; }
        public TaskCompletionSource<IJSObjectReference>? PendingMount { get; init; }
        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) => InvokeAsync<T>(identifier, default, args);
        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            Calls.Add(identifier);
            if (identifier == "mount" && PendingMount is not null) return new ValueTask<T>(WaitForMount<T>(PendingMount.Task));
            return ValueTask.FromResult(identifier is "import" or "mount" ? (T)(object)this : default!);
        }
        private static async Task<T> WaitForMount<T>(Task<IJSObjectReference> pending) => (T)(object)(await pending);
        public ValueTask DisposeAsync() { ReferencesDisposed++; return ValueTask.CompletedTask; }
    }
}
