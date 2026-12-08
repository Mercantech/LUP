using System.Globalization;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Auth;
using Mercantec.Tech.Web.Updates;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Pages.Teacher;

public partial class Updates : IDisposable
{
    [Inject] private AuthService Auth { get; set; } = default!;
    [Inject] private AuthRedirect Redirect { get; set; } = default!;
    [Inject] private ViewAsStudentContext ViewAs { get; set; } = default!;
    [Inject] private PlatformUpdatesClient Client { get; set; } = default!;
    [Inject] private IJSRuntime Js { get; set; } = default!;
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private const int PageSize = 6;
    private bool CanRead => Auth.IsInitialized && Redirect.ShowsTeacherChrome;
    private PlatformUpdate[] _entries = [];
    private int _visibleCount;
    private readonly Dictionary<string, string> _images = [];
    private readonly HashSet<string> _pendingImages = [];
    private readonly HashSet<string> _failedImages = [];
    private SemaphoreSlim _imageSlots = new(4);
    private CancellationTokenSource? _request;
    private int _generation;
    private bool _loading;
    private string? _error;
    private string? _account;
    private UpdateImage? _zoom;
    private string? _zoomTitle;
    private bool _openZoom;
    private ElementReference _dialog;
    private ElementReference _moreFooter;
    private int _watchedGeneration;
    private DotNetObjectReference<Updates>? _scrollBridge;
    private IJSObjectReference? _scrollObserver;
    private IJSObjectReference? _module;
    private bool _disposed;

    protected override async Task OnInitializedAsync()
    {
        Auth.AuthStateChanged += OnAccountChanged;
        ViewAs.Changed += OnAccountChanged;
        if (CanRead) await Load();
    }

    private void OnAccountChanged() => _ = InvokeAsync(async () =>
    {
        if (_disposed) return;
        if (!CanRead || _account != Auth.Subject) await Load();
        StateHasChanged();
    });

    private async Task Load()
    {
        _request?.Cancel();
        _request?.Dispose();
        _request = new CancellationTokenSource();
        _imageSlots = new SemaphoreSlim(4);
        var ct = _request.Token;
        var generation = ++_generation;
        _entries = [];
        _visibleCount = 0;
        _images.Clear();
        _pendingImages.Clear();
        _failedImages.Clear();
        _error = null;
        _loading = false;
        _account = CanRead ? Auth.Subject : null;
        await CloseZoom();
        if (!CanRead || _disposed) return;
        _loading = true;
        try
        {
            var entries = await Client.Get(ct);
            if (!IsCurrent(generation)) return;
            _entries = entries.OrderByDescending(e => e.Date).ToArray();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is PlatformUpdatesException or HttpRequestException)
        {
            if (IsCurrent(generation)) _error = ex is PlatformUpdatesException ? ex.Message : "Opdateringerne kunne ikke hentes. Prøv igen.";
        }
        finally { if (IsCurrent(generation)) _loading = false; }
        if (IsCurrent(generation)) await ShowMore();
    }

    private async Task ShowMore()
    {
        if (!CanRead || _request is null || _visibleCount >= _entries.Length) return;
        var start = _visibleCount;
        _visibleCount = Math.Min(start + PageSize, _entries.Length);
        var images = _entries[start.._visibleCount].Where(entry => entry.After is not null)
            .SelectMany(entry => new[] { entry.Before, entry.After }).OfType<UpdateImage>()
            .DistinctBy(image => image.Id)
            .Where(image => !_images.ContainsKey(image.Id) && !_failedImages.Contains(image.Id)).ToArray();
        StateHasChanged();
        await Task.WhenAll(images.Select(image => LoadImage(image.Id)));
    }

    private bool IsCurrent(int generation) => !_disposed && CanRead && generation == _generation && _account == Auth.Subject;

    [JSInvokable]
    public Task ShowMoreOnScroll(int generation, int visibleCount) =>
        IsCurrent(generation) && visibleCount == _visibleCount ? ShowMore() : Task.CompletedTask;

    private async Task LoadImage(string id)
    {
        if (!CanRead || _request is null || !_pendingImages.Add(id)) return;
        var generation = _generation;
        var ct = _request.Token;
        var slots = _imageSlots;
        _failedImages.Remove(id);
        try
        {
            await slots.WaitAsync(ct);
            try
            {
                var source = await Client.Image(id, ct);
                if (IsCurrent(generation)) _images[id] = source;
            }
            finally { slots.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is PlatformUpdatesException or HttpRequestException)
        {
            if (IsCurrent(generation)) _failedImages.Add(id);
        }
        finally
        {
            if (IsCurrent(generation))
            {
                _pendingImages.Remove(id);
                StateHasChanged();
            }
        }
    }

    private void Zoom(UpdateImage image, string title, string label)
    {
        if (!CanRead || !_images.ContainsKey(image.Id)) return;
        _zoom = image;
        _zoomTitle = $"{title} · {label}";
        _openZoom = true;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await ObserveMore();
        if (!_openZoom || !CanRead || _zoom is null) return;
        _openZoom = false;
        _module ??= await Js.InvokeAsync<IJSObjectReference>("import", "./js/platform-updates.js?v=scroll-20261208");
        if (_module is not null && CanRead && _zoom is not null) await _module.InvokeVoidAsync("open", _dialog);
    }

    private async Task ObserveMore()
    {
        var generation = _generation;
        var observe = IsCurrent(generation) && _visibleCount > 0 && _visibleCount < _entries.Length;
        if (observe && _watchedGeneration == generation) return;

        var previous = _scrollObserver;
        _scrollObserver = null;
        _watchedGeneration = observe ? generation : 0;
        await DisconnectObserver(previous);
        if (!observe || !IsCurrent(generation) || _visibleCount >= _entries.Length) return;

        _module ??= await Js.InvokeAsync<IJSObjectReference>("import", "./js/platform-updates.js?v=scroll-20261208");
        if (_module is null || !IsCurrent(generation) || _visibleCount >= _entries.Length) return;
        _scrollBridge ??= DotNetObjectReference.Create(this);
        var observer = await _module.InvokeAsync<IJSObjectReference>("watchMore", _moreFooter, _scrollBridge);
        if (IsCurrent(generation) && _visibleCount < _entries.Length) _scrollObserver = observer;
        else await DisconnectObserver(observer);
    }

    private static async Task DisconnectObserver(IJSObjectReference? observer)
    {
        if (observer is null) return;
        await observer.InvokeVoidAsync("disconnect");
        await observer.DisposeAsync();
    }

    private async Task CloseZoom()
    {
        var wasOpen = _zoom is not null;
        ClearZoom();
        if (wasOpen && _module is not null) await _module.InvokeVoidAsync("close", _dialog);
    }

    private void ClearZoom() { _zoom = null; _zoomTitle = null; _openZoom = false; }

    public void Dispose()
    {
        _disposed = true;
        Auth.AuthStateChanged -= OnAccountChanged;
        ViewAs.Changed -= OnAccountChanged;
        _request?.Cancel();
        _request?.Dispose();
        ClearZoom();
        _images.Clear();
        _scrollBridge?.Dispose();
        _ = DisconnectObserver(_scrollObserver);
        if (_module is not null) _ = _module.DisposeAsync();
    }
}
