using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

// Holds the studio's panels and knows which are docked in the studio window and which float as windows of their own.
internal sealed class PanelHost
{
    private readonly StudioLayoutStore layouts;
    private readonly IPluginLog log;
    private readonly Dictionary<IStudioPanel, PanelWindow> windows;
    private readonly HashSet<IStudioPanel> faulted = [];

    public PanelHost(IReadOnlyList<IStudioPanel> panels, Workbench bench, StudioLayoutStore layouts, IPluginLog log)
    {
        this.layouts = layouts;
        this.log = log;
        Panels = panels;
        windows = panels.ToDictionary(panel => panel, panel => new PanelWindow(panel, this, bench, log));
        foreach (var (panel, window) in windows)
        {
            window.IsOpen = layouts.Layout.IsFloating(panel.Title);
        }
    }

    public IReadOnlyList<IStudioPanel> Panels { get; }

    public IEnumerable<PanelWindow> Windows => windows.Values;

    public Func<bool> IsStudioOpen { get; set; } = () => false;

    public bool StudioIsOpen => IsStudioOpen();

    public bool AFloatingPanelHasFocus => StudioIsOpen && windows.Values.Any(window => window.IsOpen && window.IsFocused);

    public bool IsFloating(IStudioPanel panel) => layouts.Layout.IsFloating(panel.Title);

    public void Float(IStudioPanel panel)
    {
        layouts.Change(layout => layout.Floated(panel.Title, true));
        windows[panel].IsOpen = true;
    }

    public void Dock(IStudioPanel panel)
    {
        layouts.Change(layout => layout.Floated(panel.Title, false));
        windows[panel].IsOpen = false;
    }

    // One panel's fault is shown in its place and logged once. The rest of the studio keeps working.
    public void Draw(IStudioPanel panel)
    {
        try
        {
            panel.Draw();
            faulted.Remove(panel);
        }
        catch (Exception failure)
        {
            if (faulted.Add(panel))
            {
                log.Error(failure, "Could not draw the {Panel} panel", panel.Title);
            }

            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, $"The {panel.Title} panel could not be drawn. The details are in the plugin log (/xllog).", Palette.Bad);
        }
    }
}

internal sealed class PanelWindow : ThemedWindow
{
    private readonly IStudioPanel panel;
    private readonly PanelHost host;
    private readonly Workbench bench;

    public PanelWindow(IStudioPanel panel, PanelHost host, Workbench bench, IPluginLog log)
        : base($"{panel.Title}###phantasmagoria-panel-{panel.Title}", log)
    {
        this.panel = panel;
        this.host = host;
        this.bench = bench;
        Size = new System.Numerics.Vector2(440f, 520f);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new System.Numerics.Vector2(280f, 200f) };
        RespectCloseHotkey = false;
        TitleBarButtons.Add(new TitleBarButton
        {
            Icon = FontAwesomeIcon.Compress,
            ShowTooltip = () => ImGui.SetTooltip("Dock this panel in the studio again"),
            Click = _ => host.Dock(panel),
        });
    }

    public override bool DrawConditions() => host.StudioIsOpen;

    public override void OnClose() => host.Dock(panel);

    protected override void DrawContents()
    {
        if (bench.Stage is null)
        {
            Kit.EmptyState(FontAwesomeIcon.DoorOpen, "No stage here", "Scenes exist only inside a house or on its yard.");
            return;
        }

        host.Draw(panel);
    }
}
