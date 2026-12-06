using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

// Holds the studio's panels and knows which the layout has, as a tab in the window or a place on a rail, and which float
// as windows of their own.
internal sealed class PanelHost
{
    private readonly Workbench bench;
    private readonly StudioLayoutStore layouts;
    private readonly IPluginLog log;
    private readonly Dictionary<IStudioPanel, PanelWindow> windows;
    private readonly HashSet<IStudioPanel> faulted = [];
    private readonly IHoldsPanels[] holders;
    private readonly HashSet<IStudioPanel> wantedInFront = [];
    private readonly Dictionary<PanelSlot, List<IStudioPanel>> docked = [];
    private (object? Floating, Workspace Workspace)? dockedFor;

    public PanelHost(IReadOnlyList<IStudioPanel> panels, Workbench bench, StudioLayoutStore layouts, IPluginLog log)
    {
        this.bench = bench;
        this.layouts = layouts;
        this.log = log;
        Panels = panels;
        holders = [.. panels.OfType<IHoldsPanels>()];
        layouts.Change(layout => layout.FloatingOnly([.. panels.Select(panel => panel.Title)]));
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

    public bool IsHeld(IStudioPanel panel) => holders.Any(holder => holder.Holds(panel));

    public void Float(IStudioPanel panel)
    {
        layouts.Change(layout => layout.Floated(panel.Title, true));
        windows[panel].IsOpen = true;
    }

    // Shows a panel to someone who asked for it from elsewhere: its tab comes to the front, or its window does.
    // A panel the workspace leaves out is shown in the panel that holds it, or else in the nearest workspace that has it.
    public void BringForward(IStudioPanel panel)
    {
        (panel as IHearsItsTab)?.TabWasClicked();
        if (IsFloating(panel))
        {
            windows[panel].BringToFront();
            return;
        }

        if (Workspaces.Of(layouts.Layout.Workspace).SlotOf(panel.Title) is null && holders.FirstOrDefault(holder => holder.Holds(panel)) is IStudioPanel holding)
        {
            ((IHoldsPanels)holding).Show(panel);
            BringForward(holding);
            return;
        }

        var workspace = Workspaces.NearestShowing(panel.Title, layouts.Layout.Workspace) ?? Workspace.Build;
        layouts.Change(layout => layout with { Workspace = workspace });
        wantedInFront.Add(panel);
    }

    // What was in front in one layout is put in front in the other.
    public void WantInFront(string? title)
    {
        if (Panels.FirstOrDefault(panel => panel.Title == title) is { } panel && !IsFloating(panel))
        {
            wantedInFront.Add(panel);
        }
    }

    public void BringForward(string title)
    {
        if (Panels.FirstOrDefault(panel => panel.Title == title) is { } panel)
        {
            BringForward(panel);
        }
    }

    public bool IsWantedInFront(IStudioPanel panel) => wantedInFront.Remove(panel);

    // The panels the layout has in one part of the workspace, in the order the workspace names them.
    // A panel the workspaces do not name and no panel holds, as one added later would be, docks in Build where its own home says.
    public IReadOnlyList<IStudioPanel> Docked(PanelSlot slot)
    {
        var layout = layouts.Layout;
        if (dockedFor is not { } known || !ReferenceEquals(known.Floating, layout.Floating) || known.Workspace != layout.Workspace)
        {
            dockedFor = (layout.Floating, layout.Workspace);
            var arrangement = layout.Arrangement;
            foreach (var place in Enum.GetValues<PanelSlot>())
            {
                docked[place] = [];
            }

            foreach (var title in arrangement.Panels)
            {
                if (Panels.FirstOrDefault(panel => panel.Title == title) is { } panel && !IsFloating(panel))
                {
                    docked[arrangement.SlotOf(title)!.Value].Add(panel);
                }
            }

            if (layout.Workspace == Workspace.Build)
            {
                foreach (var panel in Panels.Where(panel => !IsFloating(panel) && !IsHeld(panel) && Workspaces.NearestShowing(panel.Title, Workspace.Build) is null))
                {
                    docked[SlotFor(panel.Home)].Add(panel);
                }
            }
        }

        return docked[slot];
    }

    private static PanelSlot SlotFor(PanelHome home) => home switch
    {
        PanelHome.Left => PanelSlot.Left,
        PanelHome.Right => PanelSlot.Right,
        _ => PanelSlot.Centre,
    };

    public void Dock(IStudioPanel panel)
    {
        layouts.Change(layout => layout.Floated(panel.Title, false));
        windows[panel].IsOpen = false;
    }

    // One panel's fault is shown in its place and logged once. The rest of the studio keeps working.
    // Every panel is drawn through here, so a stage closed to the player is closed in all of them at once.
    // The Stages panel is the way to another stage, so it is drawn with no stage and on a closed one too.
    public static bool WorksAnywhere(IStudioPanel panel) => panel.Title == Workspaces.Stages;

    public void Draw(IStudioPanel panel)
    {
        if (bench.ClosedStage is { } closed && !WorksAnywhere(panel))
        {
            Kit.EmptyState(FontAwesomeIcon.Lock, "Closed", StudioAccess.ClosedNotice(closed));
            return;
        }

        try
        {
            panel.Draw();
            faulted.Remove(panel);
            wantedInFront.Remove(panel);
        }
        catch (Exception failure)
        {
            if (faulted.Add(panel))
            {
                log.Error(failure, "Could not draw the {Panel} panel", panel.Title);
            }

            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, $"{panel.Title} couldn't be drawn. See /xllog.", Palette.Bad);
        }
    }
}

internal sealed class PanelWindow : ThemedWindow
{
    private readonly IStudioPanel panel;
    private readonly PanelHost host;
    private readonly Workbench bench;
    private bool hadFocus;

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
            ShowTooltip = () => ImGui.SetTooltip("Dock in the Studio"),
            Click = _ => host.Dock(panel),
        });
    }

    public override bool DrawConditions() => host.StudioIsOpen;

    public override void OnClose() => host.Dock(panel);

    protected override void DrawContents()
    {
        if (bench.Stage is null && !PanelHost.WorksAnywhere(panel))
        {
            Kit.EmptyState(FontAwesomeIcon.DoorOpen, "Not in a house", "Scenes are built in a house or its yard.");
            return;
        }

        HearFocusArriving();
        host.Draw(panel);
    }

    // A floating panel has no tab to click, so coming into focus stands for it.
    private void HearFocusArriving()
    {
        var hasFocus = ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows);
        if (hasFocus && !hadFocus)
        {
            (panel as IHearsItsTab)?.TabWasClicked();
        }

        hadFocus = hasFocus;
    }
}
