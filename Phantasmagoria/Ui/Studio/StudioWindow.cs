using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

// The hosts' window: a toolbar, the docked panels in their homes, and a status bar.
internal sealed class StudioWindow : ThemedWindow
{
    private const float SmallestSideWidth = 180f;
    private const float SmallestUpperHeight = 140f;
    private const float SmallestLowerHeight = 120f;

    private readonly Workbench bench;
    private readonly Toolbar toolbar;
    private readonly StatusBar statusBar;
    private readonly PanelHost host;
    private readonly TableauSharing sharing;
    private readonly Dictionary<PanelHome, List<IStudioPanel>> docked = [];
    private object? dockedFor;
    private IStudioPanel? tabInFront;

    public StudioWindow(Workbench bench, Toolbar toolbar, StatusBar statusBar, PanelHost host, TableauSharing sharing, IPluginLog log)
        : base("Phantasmagoria Studio###phantasmagoria-studio", log, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        this.bench = bench;
        this.toolbar = toolbar;
        this.statusBar = statusBar;
        this.host = host;
        this.sharing = sharing;
        Size = new Vector2(1040f, 700f);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(640f, 420f) };
        host.IsStudioOpen = () => IsOpen;
    }

    public bool HasFocus => IsOpen && (IsFocused || host.AFloatingPanelHasFocus);

    protected override void DrawContents()
    {
        toolbar.Draw();
        DrawGuestNotice();
        ImGui.Separator();

        var body = ImGui.GetContentRegionAvail();
        body.Y -= StatusBar.Height + ImGui.GetStyle().ItemSpacing.Y * 2f + 1f;
        if (body.X > 1f && body.Y > 1f)
        {
            DrawBody(body);
        }

        ImGui.Separator();
        statusBar.Draw();
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            bench.Layouts.PersistChanges();
        }
    }

    private void DrawGuestNotice()
    {
        if (sharing.Stage is { MayPublish: false } stage)
        {
            Kit.Notice(
                FontAwesomeIcon.InfoCircle,
                $"You are a guest at {stage.VenueName}. What you change here is seen by you alone, and gives way when the hosts publish.",
                Palette.Caution);
        }
    }

    private void DrawBody(Vector2 body)
    {
        using var area = ImRaii.Child("body", body, false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!area)
        {
            return;
        }

        if (bench.Stage is null)
        {
            Kit.EmptyState(
                FontAwesomeIcon.DoorOpen,
                "No stage here",
                "Scenes exist only inside a house or on its yard. Walk into a house, or onto its plot, and the studio opens that stage.");
            return;
        }

        var left = Docked(PanelHome.Left);
        var right = Docked(PanelHome.Right);
        var below = Docked(PanelHome.Below);
        var (hasUpper, hasLower) = (left.Count + right.Count > 0, below.Count > 0);
        if (!hasUpper && !hasLower)
        {
            Kit.EmptyState(FontAwesomeIcon.WindowRestore, "Every panel is floating", "Close a floating panel's window, or use the button in its title bar, to dock it here again.");
            return;
        }

        var spacing = ImGui.GetStyle().ItemSpacing;
        using var tight = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        var divisible = body.Y - Divider.Thickness;
        var upperHeight = hasUpper && hasLower
            ? SplitPane.FirstSize(divisible, 1f - bench.Layouts.Layout.BrowserShare, Kit.Scaled(SmallestUpperHeight), Kit.Scaled(SmallestLowerHeight))
            : body.Y;

        if (hasUpper)
        {
            DrawUpper(left, right, new Vector2(body.X, upperHeight), spacing);
        }

        if (hasUpper && hasLower)
        {
            var dragged = Divider.BetweenRows("between-rows", body.X);
            if (dragged != 0f)
            {
                var share = 1f - SplitPane.FractionAfterDrag(divisible, upperHeight, dragged, Kit.Scaled(SmallestUpperHeight), Kit.Scaled(SmallestLowerHeight));
                bench.Layouts.Change(layout => layout with { BrowserShare = share });
            }
        }

        if (hasLower)
        {
            DrawPane("lower", below, new Vector2(body.X, hasUpper ? divisible - upperHeight : body.Y), spacing, alwaysTabbed: true);
        }
    }

    private void DrawUpper(IReadOnlyList<IStudioPanel> left, IReadOnlyList<IStudioPanel> right, Vector2 size, Vector2 spacing)
    {
        if (left.Count == 0 || right.Count == 0)
        {
            DrawPane("upper", left.Count > 0 ? left : right, size, spacing);
            return;
        }

        var divisible = size.X - Divider.Thickness;
        var smallest = Kit.Scaled(SmallestSideWidth);
        var leftWidth = SplitPane.FirstSize(divisible, bench.Layouts.Layout.OutlinerShare, smallest, smallest);
        DrawPane("left", left, new Vector2(leftWidth, size.Y), spacing);
        ImGui.SameLine();
        var dragged = Divider.BetweenColumns("between-columns", size.Y);
        if (dragged != 0f)
        {
            var share = SplitPane.FractionAfterDrag(divisible, leftWidth, dragged, smallest, smallest);
            bench.Layouts.Change(layout => layout with { OutlinerShare = share });
        }

        ImGui.SameLine();
        DrawPane("right", right, new Vector2(divisible - leftWidth, size.Y), spacing);
    }

    private void DrawPane(string id, IReadOnlyList<IStudioPanel> panels, Vector2 size, Vector2 spacing, bool alwaysTabbed = false)
    {
        using var pane = ImRaii.Child(id, new Vector2(MathF.Max(size.X, 1f), MathF.Max(size.Y, 1f)), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        using var roomy = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, spacing);
        if (!pane)
        {
            return;
        }

        if (panels.Count == 1 && !alwaysTabbed)
        {
            DrawTitled(panels[0]);
        }
        else
        {
            DrawTabbed(panels);
        }
    }

    private void DrawTitled(IStudioPanel panel)
    {
        ImGui.AlignTextToFramePadding();
        Kit.Icon(panel.Icon, Palette.Accent);
        ImGui.SameLine();
        Kit.Heading(panel.Title);
        ImGui.SameLine();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - Kit.IconButtonWidth));
        if (Kit.IconButton(FontAwesomeIcon.ExternalLinkAlt, $"Float the {panel.Title} panel as a window of its own", bare: true))
        {
            host.Float(panel);
        }

        DrawContentsOf(panel);
    }

    private void DrawTabbed(IReadOnlyList<IStudioPanel> panels)
    {
        using var tabs = ImRaii.TabBar("panels", ImGuiTabBarFlags.FittingPolicyScroll);
        if (!tabs)
        {
            return;
        }

        foreach (var panel in panels)
        {
            using var tab = ImRaii.TabItem(panel.Title);
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            {
                host.Float(panel);
            }

            if (tab)
            {
                tabInFront = panel;
                DrawContentsOf(panel);
            }
        }

        if (ImGui.TabItemButton("Float", ImGuiTabItemFlags.Trailing) && tabInFront is { } inFront && panels.Contains(inFront))
        {
            host.Float(inFront);
        }

        Kit.Tip("Float the panel in front as a window of its own. Closing that window docks it here again.");
    }

    private void DrawContentsOf(IStudioPanel panel)
    {
        using var contents = ImRaii.Child($"contents-{panel.Title}", Vector2.Zero, false);
        if (contents)
        {
            host.Draw(panel);
        }
    }

    private List<IStudioPanel> Docked(PanelHome home)
    {
        var floating = bench.Layouts.Layout.Floating;
        if (!ReferenceEquals(dockedFor, floating))
        {
            dockedFor = floating;
            foreach (var place in Enum.GetValues<PanelHome>())
            {
                docked[place] = [.. host.Panels.Where(panel => panel.Home == place && !host.IsFloating(panel))];
            }
        }

        return docked[home];
    }
}
