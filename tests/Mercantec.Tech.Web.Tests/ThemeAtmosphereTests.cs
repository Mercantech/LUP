using Bunit;
using Mercantec.Tech.Web.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Tests;

public sealed class ThemeAtmosphereTests
{
    [Fact]
    public async Task Decoration_mount_and_disposal_are_owned_by_the_layout_component()
    {
        await using var context = new BunitContext();
        var javascript = new AtmosphereJavaScript();
        context.Services.AddSingleton<IJSRuntime>(javascript);
        var component = context.Render<ThemeAtmosphere>();
        Assert.True(component.Find("[data-seasonal-atmosphere]").HasAttribute("hidden"));
        Assert.Single(component.FindAll("[data-seasonal-garlands][aria-hidden='true']"));
        Assert.False(component.Find("[data-seasonal-particles]").HasAttribute("aria-hidden"));
        Assert.Equal(new[] { "import", "mount" }, javascript.Calls);
        await component.InvokeAsync(() => component.Instance.DisposeAsync().AsTask());
        await component.InvokeAsync(() => component.Instance.DisposeAsync().AsTask());
        Assert.Equal(1, javascript.Calls.Count(call => call == "dispose"));
        Assert.Equal(2, javascript.ReferencesDisposed);
    }

    [Fact]
    public async Task A_late_controller_is_disposed_instead_of_starting_after_navigation()
    {
        await using var context = new BunitContext();
        var pending = new TaskCompletionSource<IJSObjectReference>(TaskCreationOptions.RunContinuationsAsynchronously);
        var javascript = new AtmosphereJavaScript { PendingMount = pending };
        context.Services.AddSingleton<IJSRuntime>(javascript);
        var component = context.Render<ThemeAtmosphere>();
        component.WaitForAssertion(() => Assert.Contains("mount", javascript.Calls));
        await component.InvokeAsync(() => component.Instance.DisposeAsync().AsTask());
        await component.InvokeAsync(() => pending.SetResult(javascript));
        component.WaitForAssertion(() => Assert.Equal(1, javascript.Calls.Count(call => call == "dispose")));
        Assert.Equal(2, javascript.ReferencesDisposed);
    }

    [Fact]
    public async Task An_unavailable_optional_module_does_not_break_the_page()
    {
        await using var context = new BunitContext();
        var javascript = new AtmosphereJavaScript { ImportUnavailable = true };
        context.Services.AddSingleton<IJSRuntime>(javascript);
        var component = context.Render<ThemeAtmosphere>();
        Assert.True(component.Find("[data-seasonal-atmosphere]").HasAttribute("hidden"));
        Assert.Equal(new[] { "import" }, javascript.Calls);
    }

    private sealed class AtmosphereJavaScript : IJSRuntime, IJSObjectReference
    {
        public List<string> Calls { get; } = [];
        public int ReferencesDisposed { get; private set; }
        public bool ImportUnavailable { get; init; }
        public TaskCompletionSource<IJSObjectReference>? PendingMount { get; init; }
        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) => InvokeAsync<T>(identifier, default, args);
        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            Calls.Add(identifier);
            if (identifier == "import" && ImportUnavailable) throw new JSException("Offline test module");
            if (identifier == "mount" && PendingMount is not null) return new ValueTask<T>(WaitForMount<T>(PendingMount.Task));
            return ValueTask.FromResult(identifier is "import" or "mount" ? (T)(object)this : default!);
        }
        private static async Task<T> WaitForMount<T>(Task<IJSObjectReference> pending) => (T)(object)(await pending);
        public ValueTask DisposeAsync() { ReferencesDisposed++; return ValueTask.CompletedTask; }
    }
}
