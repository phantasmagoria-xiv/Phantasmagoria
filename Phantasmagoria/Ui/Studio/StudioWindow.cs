using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

// The hosts' window: a title bar, a tool row, the workspace's panels in three columns, and a status bar.
internal sealed class StudioWindow : ThemedWindow
{
    private const float SmallestSideWidth = 200f;
    private const float SmallestCentreWidth = 300f;
    private const float SmallestUpperHeight = 140f;
    private const float SmallestLowerHeight = 120f;

    private readonly Workbench bench;
    private readonly TitleBar titleBar;
    private readonly ToolRow toolRow;
    private readonly StatusBar statusBar;
    private readonly SharingControls sharing;
    private readonly LanternLink lantern;
    private readonly CommandBox commandBox;
    private readonly PanelHost host;
    private readonly Action openSettings;
    private readonly Action openPlaybill;
    private readonly Dictionary<PanelSlot, List<IStudioPanel>> docked = [];
    private (object? Floating, Workspace Workspace)? dockedFor;
    private IStudioPanel? tabInFront;
    private bool escapeHadSomethingSmallerToClose;
    private int drawnInFrame = -1;

    public StudioWindow(
        Workbench bench,
        TitleBar titleBar,
        ToolRow toolRow,
        StatusBar statusBar,
        SharingControls sharing,
        LanternLink lantern,
        CommandBox commandBox,
        PanelHost host,
        Action openSettings,
        Action openPlaybill,
        IPluginLog log)
        : base("Phantasmagoria Studio###phantasmagoria-studio", log, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        this.bench = bench;
        this.titleBar = titleBar;
        this.toolRow = toolRow;
        this.statusBar = statusBar;
        this.sharing = sharing;
        this.lantern = lantern;
        this.commandBox = commandBox;
        this.host = host;
        this.openSettings = openSettings;
        this.openPlaybill = openPlaybill;
        Size = new Vector2(1100f, 720f);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(720f, 460f) };
        host.IsStudioOpen = () => IsOpen;
        bench.ShowPanel = host.BringForward;
    }

    public bool HasFocus => IsOpen && (IsFocused || host.AFloatingPanelHasFocus);

    public bool WasDrawnThisFrame => drawnInFrame == ImGui.GetFrameCount();

    // Where the middle of the window last was, for what should open over it.
    public Vector2? Centre { get; private set; }

    // Esc stops the placing, closes a menu or the command box, or leaves a text box first; only then does it close the studio.
    // What Esc closed is already gone in the frame it is pressed, so the frame before is remembered.
    public override void Update()
    {
        var somethingSmaller = ImGui.GetIO().WantTextInput || Kit.APopupIsOpen;
        RespectCloseHotkey = !bench.Placement.HoldsEscape && !commandBox.IsOpen && !somethingSmaller && !escapeHadSomethingSmallerToClose;
        escapeHadSomethingSmallerToClose = somethingSmaller;
    }

    protected override void DrawContents()
    {
        drawnInFrame = ImGui.GetFrameCount();
        Centre = ImGui.GetWindowPos() + ImGui.GetWindowSize() / 2f;
        titleBar.Draw();
        toolRow.Draw();
        sharing.DrawMenu();
        DrawPlacingBanner();
        AnnouncementBanner.Draw(lantern);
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

    private void DrawPlacingBanner()
    {
        var placement = bench.Placement;
        if (!placement.IsArmed)
        {
            return;
        }

        var padding = ImGui.GetStyle().FramePadding;
        var corner = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight() + padding.Y * 2f);
        var canvas = ImGui.GetWindowDrawList();
        var rounding = Kit.Scaled(4f);
        canvas.AddRectFilled(corner, corner + size, Palette.Packed(Palette.Faded(Palette.Accent, 0.18f)), rounding);
        canvas.AddRect(corner, corner + size, Palette.Packed(Palette.Accent), rounding);

        var stopWidth = Kit.ButtonWidth("Stop");
        var what = $"Placing {placement.Label} — click in the world to place one";
        ImGui.SetCursorScreenPos(corner + padding);
        ImGui.AlignTextToFramePadding();
        Kit.Icon(FontAwesomeIcon.HandPointer, Palette.Accent);
        ImGui.SameLine();
        var room = ImGui.GetContentRegionAvail().X - stopWidth - padding.X * 2f;
        ImGui.TextUnformatted(Kit.Fitted(what, room));
        ImGui.SameLine();
        var left = ImGui.GetContentRegionAvail().X - stopWidth - padding.X - ImGui.GetStyle().ItemSpacing.X;
        if (left >= ImGui.CalcTextSize(PlacementTool.HowToStop).X)
        {
            Kit.Muted(PlacementTool.HowToStop);
            ImGui.SameLine();
        }

        ImGui.SetCursorScreenPos(new Vector2(corner.X + size.X - stopWidth - padding.X, corner.Y + padding.Y));
        if (Kit.Button("Stop", PlacementTool.HowToStop))
        {
            bench.StopPlacing();
        }

        ImGui.SetCursorScreenPos(new Vector2(corner.X, corner.Y + size.Y));
        ImGui.Dummy(new Vector2(size.X, 0f));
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
                "Not in a house",
                "Scenes can be built only inside a house or in its yard. Walk into a house, or onto its plot, and the Studio opens the scene for that place.");
            return;
        }

        if (bench.ClosedStage is { } closed)
        {
            DrawClosed(closed);
            return;
        }

        var (left, centre, below, right) = (Docked(PanelSlot.Left), Docked(PanelSlot.Centre), Docked(PanelSlot.Below), Docked(PanelSlot.Right));
        if (left.Count + centre.Count + below.Count + right.Count == 0)
        {
            Kit.EmptyState(FontAwesomeIcon.WindowRestore, "Every panel is floating", "To put a panel back here, close its window or use the button in its title bar.");
            return;
        }

        var spacing = ImGui.GetStyle().ItemSpacing;
        using var tight = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        var (smallestSide, smallestCentre) = (Kit.Scaled(SmallestSideWidth), Kit.Scaled(SmallestCentreWidth));
        var sides = (left.Count > 0 ? 1 : 0) + (right.Count > 0 ? 1 : 0);
        var hasCentre = centre.Count + below.Count > 0;
        if (sides > 0 && body.X < smallestSide * sides + smallestCentre + Divider.Thickness * sides)
        {
            DrawPane("all", [.. left, .. centre, .. below, .. right], body, spacing, alwaysTabbed: true);
            return;
        }

        if (!hasCentre)
        {
            DrawSidesAlone(left, right, body, spacing);
            return;
        }

        var splits = bench.Layouts.Layout.SplitsOf(bench.Workspace);
        var divisible = body.X - Divider.Thickness * sides;
        var leftWidth = left.Count > 0 ? Math.Clamp(divisible * splits.Left, smallestSide, divisible - smallestCentre - (right.Count > 0 ? smallestSide : 0f)) : 0f;
        var rightWidth = right.Count > 0 ? Math.Clamp(divisible * splits.Right, smallestSide, divisible - leftWidth - smallestCentre) : 0f;

        if (left.Count > 0)
        {
            DrawPane("left", left, new Vector2(leftWidth, body.Y), spacing);
            ImGui.SameLine();
            var dragged = Divider.BetweenColumns("left-divider", body.Y);
            if (dragged != 0f)
            {
                var share = Math.Clamp(leftWidth + dragged, smallestSide, divisible - rightWidth - smallestCentre) / divisible;
                ChangeSplits(kept => kept with { Left = share });
            }

            ImGui.SameLine();
        }

        DrawCentre(centre, below, new Vector2(divisible - leftWidth - rightWidth, body.Y), spacing, splits);
        if (right.Count > 0)
        {
            ImGui.SameLine();
            var dragged = Divider.BetweenColumns("right-divider", body.Y);
            if (dragged != 0f)
            {
                var share = Math.Clamp(rightWidth - dragged, smallestSide, divisible - leftWidth - smallestCentre) / divisible;
                ChangeSplits(kept => kept with { Right = share });
            }

            ImGui.SameLine();
            DrawPane("right", right, new Vector2(rightWidth, body.Y), spacing);
        }
    }

    // A guest is shown nothing of how a venue is staged: one notice, and the two windows that are theirs.
    private void DrawClosed(SharedStage closed)
    {
        var notice = StudioAccess.ClosedNotice(closed);
        var available = ImGui.GetContentRegionAvail();
        var buttons = Kit.IconTextButtonWidth(FontAwesomeIcon.TicketAlt, "Open the Playbill") + ImGui.GetStyle().ItemSpacing.X + Kit.IconTextButtonWidth(FontAwesomeIcon.Cog, "Open Settings");
        var noticeWidth = MathF.Min(ImGui.CalcTextSize(notice).X, available.X);
        ImGui.SetCursorPos(new Vector2(MathF.Max((available.X - noticeWidth) / 2f, 0f), MathF.Max(available.Y * 0.4f - ImGui.GetFrameHeight(), 0f)));
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + noticeWidth);
        ImGui.TextUnformatted(notice);
        ImGui.PopTextWrapPos();
        ImGui.Spacing();
        ImGui.SetCursorPosX(MathF.Max((available.X - buttons) / 2f, 0f));
        if (Kit.IconTextButton(FontAwesomeIcon.TicketAlt, "Open the Playbill", "What this venue shows you, and what you have allowed."))
        {
            openPlaybill();
        }

        ImGui.SameLine();
        if (Kit.IconTextButton(FontAwesomeIcon.Cog, "Open Settings", null))
        {
            openSettings();
        }
    }

    private void DrawSidesAlone(IReadOnlyList<IStudioPanel> left, IReadOnlyList<IStudioPanel> right, Vector2 size, Vector2 spacing)
    {
        if (left.Count == 0 || right.Count == 0)
        {
            DrawPane("side", left.Count > 0 ? left : right, size, spacing);
            return;
        }

        var divisible = size.X - Divider.Thickness;
        var smallest = Kit.Scaled(SmallestSideWidth);
        var leftWidth = SplitPane.FirstSize(divisible, 0.5f, smallest, smallest);
        DrawPane("left", left, new Vector2(leftWidth, size.Y), spacing);
        ImGui.SameLine();
        ImGui.Dummy(new Vector2(Divider.Thickness, size.Y));
        ImGui.SameLine();
        DrawPane("right", right, new Vector2(divisible - leftWidth, size.Y), spacing);
    }

    private void DrawCentre(IReadOnlyList<IStudioPanel> upper, IReadOnlyList<IStudioPanel> lower, Vector2 size, Vector2 spacing, WorkspaceSplits splits)
    {
        using var column = ImRaii.Child("centre", new Vector2(MathF.Max(size.X, 1f), MathF.Max(size.Y, 1f)), false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!column)
        {
            return;
        }

        if (upper.Count == 0 || lower.Count == 0)
        {
            DrawPane("only", upper.Count > 0 ? upper : lower, size, spacing);
            return;
        }

        var divisible = size.Y - Divider.Thickness;
        var (smallestUpper, smallestLower) = (Kit.Scaled(SmallestUpperHeight), Kit.Scaled(SmallestLowerHeight));
        var upperHeight = SplitPane.FirstSize(divisible, 1f - splits.Below, smallestUpper, smallestLower);
        DrawPane("upper", upper, new Vector2(size.X, upperHeight), spacing);
        var dragged = Divider.BetweenRows("centre-divider", size.X);
        if (dragged != 0f)
        {
            var share = 1f - SplitPane.FractionAfterDrag(divisible, upperHeight, dragged, smallestUpper, smallestLower);
            ChangeSplits(kept => kept with { Below = share });
        }

        DrawPane("lower", lower, new Vector2(size.X, divisible - upperHeight), spacing);
    }

    private void ChangeSplits(Func<WorkspaceSplits, WorkspaceSplits> change)
    {
        var workspace = bench.Workspace;
        bench.Layouts.Change(layout => layout.WithSplits(workspace, change(layout.SplitsOf(workspace))));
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
        if (Kit.IconButton(FontAwesomeIcon.ExternalLinkAlt, $"Open {panel.Title} as a window", bare: true))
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
            using var tab = ImRaii.TabItem(panel.Title, host.IsWantedInFront(panel) ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None);
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            {
                host.Float(panel);
            }
            else if (ImGui.IsItemClicked(ImGuiMouseButton.Left))
            {
                if (panel is IHearsItsTab hearing)
                {
                    hearing.TabWasClicked();
                }
                else
                {
                    bench.LookAtTheSelection();
                }
            }

            if (tab)
            {
                tabInFront = panel;
                DrawContentsOf(panel);
            }
        }

        bool floatIt;
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            floatIt = ImGui.TabItemButton($"{FontAwesomeIcon.ExternalLinkAlt.ToIconString()}##float", ImGuiTabItemFlags.Trailing);
        }

        if (floatIt && tabInFront is { } inFront && panels.Contains(inFront))
        {
            host.Float(inFront);
        }

        Kit.Tip("Open as a window. Close it to dock again.");
    }

    private void DrawContentsOf(IStudioPanel panel)
    {
        using var contents = ImRaii.Child($"contents-{panel.Title}", Vector2.Zero, false);
        if (contents)
        {
            host.Draw(panel);
        }
    }

    // A panel the workspaces do not name and no panel holds, as one added later would be, docks in Build where its own home says.
    private List<IStudioPanel> Docked(PanelSlot slot)
    {
        var layout = bench.Layouts.Layout;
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
                if (host.Panels.FirstOrDefault(panel => panel.Title == title) is { } panel && !host.IsFloating(panel))
                {
                    docked[arrangement.SlotOf(title)!.Value].Add(panel);
                }
            }

            if (layout.Workspace == Workspace.Build)
            {
                foreach (var panel in host.Panels.Where(panel => !host.IsFloating(panel) && !host.IsHeld(panel) && Workspaces.NearestShowing(panel.Title, Workspace.Build) is null))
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
}
