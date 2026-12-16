using System.Text.Json;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Notion;
using Microsoft.AspNetCore.Components;

namespace Mercantec.Tech.Web.Components;

public partial class GroupRepositoryPicker
{
    [Parameter, EditorRequired] public Guid HoldId { get; set; }
    [Parameter] public bool Disabled { get; set; }
    [Parameter] public bool Batch { get; set; }
    [Parameter] public ChooseProjectRepository? InitialSelection { get; set; }
    [Parameter] public EventCallback<ChooseProjectRepository?> SelectionChanged { get; set; }
    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter] public RenderFragment? Actions { get; set; }

    private const string Standard = "standard";
    private readonly string _selectId = $"repo-choice-{Guid.NewGuid():N}";
    private readonly string _hintId = $"repo-hint-{Guid.NewGuid():N}";
    private Guid? _hold;
    private GroupRepositoryOffer? _offer;
    private GroupRepositoryTree? _tree;
    private string _key = "";
    private string? _error, _description;
    private bool _loading, _previewing, _disposed;
    private CancellationTokenSource? _active;
    private TreeNode _root = new("", "", true);
    private readonly List<TreeNode> _directories = [];
    private readonly HashSet<TreeNode> _closed = [];
    private int _files;

    protected override Task OnParametersSetAsync()
    {
        if (_hold == HoldId) return Task.CompletedTask;
        // A roulette round may move between the main panel and an overview.
        // Recheck its previous selection against this hold before enabling Save.
        var first = !_hold.HasValue;
        _hold = HoldId;
        return Load(first ? InitialSelection : null, !first || InitialSelection != null);
    }

    public async Task ReloadAsync()
    {
        await Load(null, true);
        if (!_disposed) StateHasChanged();
    }

    private async Task Load(ChooseProjectRepository? previous, bool invalidate)
    {
        using var request = Begin();
        _offer = null;
        _key = "";
        _loading = true;
        try
        {
            if (invalidate) await SelectionChanged.InvokeAsync(null);
            if (!Current(request)) return;
            var offer = await Client.GroupRepositories(HoldId, request.Token);
            if (!Current(request)) return;
            if (offer.Templates == null || offer.Templates.Any(t => string.IsNullOrWhiteSpace(t?.FullName)))
                throw new JsonException();
            if (!offer.AllowEmpty && offer.Templates.Length == 0)
            {
                _error = "Holdet mangler en reposkabelon. Tilføj en skabelon, eller tillad Standardrepo under Projektindstillinger.";
                return;
            }
            _offer = offer;
            if (previous != null && previous.Version == offer.Version)
            {
                var value = previous.Template ?? Standard;
                if (Available(value)) await Select(value);
            }
        }
        catch (Exception ex) when (IsRequestError(ex))
        {
            if (Current(request)) _error = "Holdets reposkabeloner kunne ikke hentes. Kontrollér forbindelsen, og prøv igen.";
        }
        finally { Finish(request); }
    }

    private Task Choose(ChangeEventArgs args) => Disabled ? Task.CompletedTask : Select(args.Value as string ?? "");
    private Task RetryPreview() => Disabled ? Task.CompletedTask : Select(_key);
    private bool Available(string value) => value == Standard ? _offer?.AllowEmpty == true :
        value.Length > 0 && _offer?.Templates.Any(t => t.FullName == value) == true;

    private async Task Select(string value)
    {
        if (_offer is not { } offer) return;
        using var request = Begin();
        _key = Available(value) ? value : "";
        _previewing = _key.Length > 0 && _key != Standard;
        try
        {
            await SelectionChanged.InvokeAsync(null);
            if (!Current(request) || _key.Length == 0) return;
            if (_key == Standard)
            {
                await SelectionChanged.InvokeAsync(new ChooseProjectRepository(null, offer.Version));
                return;
            }
            var tree = await Client.GroupRepositoryPreview(HoldId, value, offer.Version, request.Token);
            if (!Current(request)) return;
            if (tree.Paths == null || tree.Paths.Any(string.IsNullOrEmpty)) throw new JsonException();
            if (!string.Equals(tree.FullName, value, StringComparison.OrdinalIgnoreCase))
            {
                Outdated();
                return;
            }
            BuildTree(tree.Paths);
            _description = offer.Templates.First(t => t.FullName == value).Description;
            _tree = tree;
            _previewing = false;
            await SelectionChanged.InvokeAsync(new ChooseProjectRepository(value, offer.Version));
        }
        catch (NotionException ex) when (ex.ErrorCode is "repository_options_changed" or "invalid_repository")
        {
            if (Current(request)) Outdated();
        }
        catch (Exception ex) when (IsRequestError(ex))
        {
            if (Current(request)) _error = "Filerne kunne ikke hentes fra GitHub. Prøv igen, eller vælg en anden skabelon.";
        }
        finally { Finish(request); }
    }

    private void Outdated()
    {
        _key = "";
        _offer = null;
        _error = "Holdets reposkabeloner er ændret. Hent mulighederne igen, og vælg på ny.";
    }

    private CancellationTokenSource Begin()
    {
        _active?.Cancel();
        _loading = _previewing = false;
        _tree = null;
        _error = _description = null;
        _root = new("", "", true);
        _directories.Clear();
        _closed.Clear();
        _files = 0;
        return _active = new();
    }

    private static bool IsRequestError(Exception ex) =>
        ex is NotionException or HttpRequestException or JsonException or OperationCanceledException;
    private bool Current(CancellationTokenSource request) =>
        !_disposed && ReferenceEquals(request, _active) && !request.IsCancellationRequested;
    private void Finish(CancellationTokenSource request)
    {
        if (!Current(request)) return;
        _active = null;
        _loading = _previewing = false;
    }

    public void Dispose()
    {
        _disposed = true;
        _active?.Cancel();
    }

    private sealed class TreeNode(string name, string path, bool folder)
    {
        internal string Name => name;
        internal string Path => path;
        internal bool IsFolder => folder;
        internal Dictionary<string, TreeNode> Children { get; } = new(StringComparer.Ordinal);
        internal IEnumerable<TreeNode> Ordered =>
            Children.Values.OrderByDescending(n => n.IsFolder).ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase);
    }

    private void BuildTree(string[] paths)
    {
        foreach (var path in paths)
        {
            var names = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var parent = _root;
            for (var i = 0; i < names.Length; i++)
            {
                var name = names[i];
                if (!parent.Children.TryGetValue(name, out var item))
                {
                    var folder = i < names.Length - 1 || path.EndsWith('/');
                    item = new(name, parent.Path + name + (folder ? "/" : ""), folder);
                    parent.Children.Add(name, item);
                    if (folder) _directories.Add(item);
                    else _files++;
                }
                parent = item;
            }
        }
        if (_files + _directories.Count > 80)
            _closed.UnionWith(_directories.Where(d => d.Path.Count(c => c == '/') > 1));
    }

    private void Toggle(TreeNode node)
    {
        if (!_closed.Add(node)) _closed.Remove(node);
    }

    private void ToggleAll()
    {
        if (_closed.Count > 0) _closed.Clear();
        else _closed.UnionWith(_directories);
    }
}
