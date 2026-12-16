using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Pages.OLC;

public partial class OlcDesigner
{
    [Parameter, EditorRequired] public OlcDisplaySettings Value { get; set; } = OlcDisplaySettings.Default;
    [Parameter] public EventCallback<OlcDisplaySettings> ValueChanged { get; set; }
    [Parameter] public string Palette { get; set; } = "local";
    [Parameter] public bool Disabled { get; set; }

    private static readonly OlcPanel[] Panels = Enum.GetValues<OlcPanel>();
    private static readonly string[] Presets = ["Automatisk", "Spejlvendt", "Kolonner", "Dokploy i fokus"];
    private static readonly string[] Fields = ["Kolonne", "Række", "Bredde", "Højde"];
    private static readonly (string Hold, string Title, string Time)[] Lessons =
    [
        ("GF2", "Programmering", "10.15"), ("H1", "Databaser", "11.30"), ("H2", "Workshop", "12.00"),
        ("H3", "Netværk", "12.30"), ("H4", "Vejledning", "13.15"), ("H5", "Prøve", "14.00")
    ];
    private static readonly (string Name, string Title)[] Deployments =
    [
        ("Atlas", "Vis batteriniveau"), ("Nova", "Tilføj SQL-øvelser"), ("Pixel", "Vis nye aftaler"),
        ("Nimbus", "Gem holdets valg"), ("Vega", "Ret søgning"), ("Luna", "Nye farver"),
        ("Orion", "Opdatér preview"), ("Komet", "Tilføj noter"), ("Måler", "Ret datofilter"),
        ("Quiz", "Gem resultater"), ("Fokus", "Vis nye mål"), ("Kompas", "Skift kort")
    ];

    private OlcPanel _selected;
    private OlcLayout? _moving;
    private ElementReference _grid;
    private IJSObjectReference? _module, _drag;
    private DotNetObjectReference<OlcDesigner>? _callbacks;
    private string? _notice;
    private bool _disposed;

    private static string Label(OlcPanel panel) => panel switch
    {
        OlcPanel.Schedule => "Holdplan", OlcPanel.Teachers => "Undervisere", _ => "Dokploy"
    };

    private static OlcLayout PresetIcon(string preset) =>
        Arrange(preset, Panels) ?? OlcLayout.Resolve(OlcDisplaySettings.Default);

    private static OlcLayout? Arrange(string preset, OlcPanel[] visible)
    {
        if (preset == "Automatisk" || visible.Length < 2) return null;
        if (preset == "Dokploy i fokus" && !visible.Contains(OlcPanel.Deployments)) return null;
        var auto = OlcLayout.Resolve(OlcDisplaySettings.Default with
        {
            ShowSchedule = visible.Contains(OlcPanel.Schedule),
            ShowTeachers = visible.Contains(OlcPanel.Teachers),
            ShowDeployments = visible.Contains(OlcPanel.Deployments)
        });
        if (preset == "Dokploy i fokus" && visible.Length == 3)
            return new(new(0, 0, 4, 8), new(0, 8, 4, 4), new(4, 0, 8, 12));
        var result = auto;
        for (var i = 0; i < visible.Length; i++)
        {
            var panel = visible[i];
            var box = auto[panel];
            var width = 12 / visible.Length;
            result = result.With(panel, preset switch
            {
                "Spejlvendt" => box with { X = 12 - box.X - box.W },
                "Kolonner" => new(i * width, 0, width, 12),
                _ => panel == OlcPanel.Deployments ? new(4, 0, 8, 12) : new(0, 0, 4, 12)
            });
        }
        return result;
    }

    private static (int Min, int Max, int Current) Limits(string field, OlcPanel panel, OlcBox box) => field switch
    {
        "Kolonne" => (1, 13 - box.W, box.X + 1),
        "Række" => (1, 13 - box.H, box.Y + 1),
        "Bredde" => (4, 12 - box.X, box.W),
        _ => (OlcLayout.MinHeight(panel), 12 - box.Y, box.H)
    };

    // Keep presets responsive to the component switches. A custom arrangement retains
    // its positions while panels are hidden, unless re-enabling one would overlap.
    public static OlcDisplaySettings WithVisibility(OlcDisplaySettings previous, OlcDisplaySettings next)
    {
        if (previous.Layout is null) return next;
        var oldPanels = Panels.Where(previous.Visible).ToArray();
        foreach (var preset in Presets)
            if (previous.Layout == Arrange(preset, oldPanels))
                return next with { Layout = Arrange(preset, Panels.Where(next.Visible).ToArray()) };
        return previous.Layout.IsValid(next) ? next : next with { Layout = null };
    }

    private Task SetNumber(OlcPanel panel, string field, int input, int current)
    {
        var delta = input - current;
        var horizontal = field is "Kolonne" or "Bredde";
        return Adjust(panel, horizontal ? delta : 0, horizontal ? 0 : delta, field is "Bredde" or "Højde");
    }

    private Task OnArrow(KeyboardEventArgs e, OlcPanel panel, bool resize) => e.Key switch
    {
        "ArrowUp" => Adjust(panel, 0, -1, resize),
        "ArrowDown" => Adjust(panel, 0, 1, resize),
        "ArrowLeft" => Adjust(panel, -1, 0, resize),
        "ArrowRight" => Adjust(panel, 1, 0, resize),
        _ => Task.CompletedTask
    };

    private Task Apply(OlcLayout? layout)
    {
        _notice = null;
        return Disabled || layout?.IsValid(Value) == false
            ? Task.CompletedTask : ValueChanged.InvokeAsync(Value with { Layout = layout });
    }

    private async Task Adjust(OlcPanel panel, int dx, int dy, bool resize)
    {
        if (Disabled || !Value.Visible(panel)) return;
        _selected = panel;
        var start = OlcLayout.Resolve(Value);
        var next = OlcPlacement.Adjust(Value, panel, dx, dy, resize);
        if (next != start) await Apply(next);
        else if (dx != 0 || dy != 0)
            _notice = "Der er ikke plads til ændringen. Gør et kort mindre, eller prøv et andet layout.";
    }

    // Only the final pointer position changes the draft. Escape and lost capture cancel the drag.
    [JSInvokable]
    public async Task Drag(OlcPanel panel, int dx, int dy, bool resize, string phase)
    {
        if (_disposed) return;
        _moving = null;
        _notice = null;
        if (!Disabled && Value.Visible(panel) && phase != "cancel")
        {
            _selected = panel;
            if (phase == "move") _moving = OlcPlacement.Adjust(Value, panel, dx, dy, resize);
            else await Adjust(panel, dx, dy, resize);
        }
        StateHasChanged();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;
        try
        {
            _module = await Js.InvokeAsync<IJSObjectReference>("import", "./js/olc-layout.js?v=1");
            if (_module is null) return;
            if (_disposed) { await _module.DisposeAsync(); return; }
            _callbacks = DotNetObjectReference.Create(this);
            _drag = await _module.InvokeAsync<IJSObjectReference>("attach", _grid, _callbacks);
        }
        catch (JSException) { _notice = "Brug felterne til placering og størrelse. Træk er ikke tilgængeligt."; StateHasChanged(); }
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        if (_drag is not null)
        {
            await _drag.InvokeVoidAsync("dispose");
            await _drag.DisposeAsync();
        }
        _callbacks?.Dispose();
        if (_module is not null) await _module.DisposeAsync();
    }
}
