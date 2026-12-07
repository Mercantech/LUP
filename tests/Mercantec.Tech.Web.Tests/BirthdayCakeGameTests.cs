using Bunit;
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
        context.Services.AddSingleton<IJSRuntime>(javascript);
        var component = context.Render<BirthdayCakeGame>();
        var launcher = component.Find("[data-cake-open]");
        Assert.Contains("birthday-launcher", launcher.ClassList);
        Assert.Contains("seasonal-launcher", launcher.ClassList);
        Assert.Equal("button", launcher.GetAttribute("type"));
        Assert.Equal("dialog", launcher.GetAttribute("aria-haspopup"));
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
        context.Services.AddSingleton<IJSRuntime>(javascript);
        var component = context.Render<BirthdayCakeGame>();
        await component.InvokeAsync(() => component.Instance.DisposeAsync().AsTask());
        await component.InvokeAsync(() => component.Instance.DisposeAsync().AsTask());
        Assert.Equal(1, javascript.Calls.Count(call => call == "dispose"));
        Assert.Equal(2, javascript.ReferencesDisposed);
    }

    private sealed class CakeJavaScript : IJSRuntime, IJSObjectReference
    {
        public List<string> Calls { get; } = [];
        public int ReferencesDisposed { get; private set; }
        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) => InvokeAsync<T>(identifier, default, args);
        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            Calls.Add(identifier);
            return ValueTask.FromResult(identifier is "import" or "mount" ? (T)(object)this : default!);
        }
        public ValueTask DisposeAsync() { ReferencesDisposed++; return ValueTask.CompletedTask; }
    }
}
