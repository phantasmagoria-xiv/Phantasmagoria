using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Panels;
using Phantasmagoria.Ui.Studio.Chrome;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells.World;

// Perform as a console along the bottom of the game's view: the timeline as a strip that opens upward, and under it the
// deck, with the beat on its left, the pads in cue order, and the master on its right with the blackout set apart.
// Every control on it is the cue pad's or the timeline's own. Light raises the same console to write cues in.
internal sealed class ShowConsole(Workbench bench, PanelHost host, CuePadPanel pads, TimelinePanel timeline, CueDeck deck, ShowControls show, BeatTools beat, Slots slots)
{
    private const float Width = 1120f;
    private const float SmallestPad = 68f;
    private const float FewestPadsBesideTheMaster = 3f;
    private const float BeatWidth = 112f;
    private const float RoomyFrom = 960f;
    private const float TimelineHeight = 250f;
    private const float MostOfTheScreen = 0.4f;

    private readonly Piece piece = new("console", slots, EdgeSlot.Bottom, fade: FadeKind.Console);
    private float masterWidth;

    public IReadOnlyList<Piece> Pieces => [piece];

    public bool IsUp => piece.WasDrawnThisFrame;

    public bool IsAtHome => piece.IsAtHome;

    public (Vector2 Min, Vector2 Max) Rect => piece.Rect;

    public bool IsRaised => Kept.ConsoleRaised;

    private WorldShellLayout Kept => bench.Layouts.Layout.InTheWorld;

    private bool WritesCues => bench.Workspace == Workspace.Light;

    public void Toggle() => Keep(kept => kept with { ConsoleRaised = !kept.ConsoleRaised });

    private void Keep(Func<WorldShellLayout, WorldShellLayout> change) =>
        bench.Layouts.Change(layout => layout.WithWorld(change(layout.InTheWorld)));

    // Either panel pulled out as a window of its own leaves the console the other. With both out there is nothing to draw.
    public void Draw(Vector2 bottomMiddle, Vector2 room)
    {
        foreach (var panel in (IStudioPanel[])[pads, timeline])
        {
            if (host.IsWantedInFront(panel))
            {
                Keep(kept => Consoles.Showing(panel.Title, kept));
            }
        }

        var (showsStrip, showsDeck) = (!host.IsFloating(timeline), !host.IsFloating(pads));
        if (bench.Stage is null || bench.IsClosed || !Consoles.IsUp(bench.Workspace, Kept) || !(showsStrip || showsDeck))
        {
            return;
        }

        using var shown = piece.Begin(bottomMiddle, new Vector2(0.5f, 1f), MathF.Min(Kit.Scaled(Width), room.X));
        if (!shown)
        {
            return;
        }

        if (showsStrip)
        {
            DrawStrip(room.Y);
        }

        if (showsDeck)
        {
            pads.DrawMacroMaker();
            pads.DrawStanding();
            pads.DrawAutomation();
            DrawDeck();
        }
    }

    // Closed, the strip names the cue in focus and shows how far through it is. Opened, the Timeline panel stands above it.
    private void DrawStrip(float screenHeight)
    {
        var open = Kept.TimelineOpen;
        if (Kit.IconButton(
                open ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronUp,
                open ? "Fold the timeline away" : "Open the timeline",
                lit: open,
                bare: true))
        {
            Keep(kept => kept with { TimelineOpen = !open });
        }

        ImGui.SameLine();
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var buttons = (Kit.IconButtonWidth + spacing) * (WritesCues ? 2f : 1f);
        DrawProgress(new Vector2(MathF.Max(ImGui.GetContentRegionAvail().X - buttons, 1f), ImGui.GetFrameHeight()));
        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.ExternalLinkAlt, $"Open {timeline.Title} as a window", bare: true))
        {
            host.Float(timeline);
        }

        if (WritesCues)
        {
            ImGui.SameLine();
            if (Kit.IconButton(FontAwesomeIcon.Times, "Lower the console (Cues raises it)", bare: true))
            {
                Keep(kept => kept with { ConsoleRaised = false });
            }
        }

        if (!open)
        {
            return;
        }

        using var held = ImRaii.Child("timeline", new Vector2(0f, MathF.Min(Kit.Scaled(TimelineHeight), screenHeight * MostOfTheScreen)), false);
        if (held)
        {
            host.Draw(timeline);
        }
    }

    private void DrawProgress(Vector2 size)
    {
        var cue = timeline.FocusedCue();
        PlayingCue? state = cue is null ? null : CuePadPanel.StateOf(deck.Playing, cue.Id);
        var corner = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);
        Kit.Tip("The cue in focus. Right-click a pad to edit its cue here.");
        var (canvas, far, rounding) = (ImGui.GetWindowDrawList(), corner + size, Kit.Scaled(4f));
        canvas.AddRectFilled(corner, far, Palette.Packed(Palette.Raised), rounding);
        if (state is { } playing)
        {
            var reach = playing.State == PlayState.Running ? size.X * Math.Clamp(playing.Progress, 0f, 1f) : size.X;
            canvas.AddRectFilled(corner, new Vector2(corner.X + reach, far.Y), Palette.Packed(Palette.Faded(CuePadPanel.TintOf(state), 0.3f)), rounding);
        }

        var words = cue is null ? "No cue yet"
            : state is null ? $"{cue.Label}  ·  {CuePadPanel.FactsOf(cue)}"
            : $"{cue.Label}  ·  {CuePadPanel.StandingOf(state)}";
        canvas.PushClipRect(corner, far, true);
        canvas.AddText(corner + new Vector2(Kit.Scaled(8f), (size.Y - ImGui.GetFontSize()) / 2f), Palette.Packed(cue is null ? Palette.Muted : Palette.Text), words);
        canvas.PopClipRect();
    }

    // Short of room for a few pads between the beat and the master, the pads take a row of their own below the two.
    private void DrawDeck()
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var available = ImGui.GetContentRegionAvail().X;
        var roomy = available >= Kit.Scaled(RoomyFrom);
        var beatWidth = Kit.Scaled(BeatWidth);
        var master = masterWidth > 0f ? masterWidth : Kit.Scaled(roomy ? 330f : 200f);
        var between = available - beatWidth - master - spacing * 2f;
        var stacked = between < Kit.Scaled(SmallestPad) * FewestPadsBesideTheMaster;

        DrawBeat(beatWidth);
        ImGui.SameLine();
        if (stacked)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - master));
            DrawMaster(roomy: false);
            DrawPads(available);
        }
        else
        {
            DrawPads(between);
            ImGui.SameLine();
            DrawMaster(roomy);
        }
    }

    private void DrawBeat(float width)
    {
        using var group = ImRaii.Group();
        beat.DrawTempo();
        beat.DrawBar(new Vector2(width, Kit.Scaled(12f)));
        beat.DrawTap(new Vector2(width, ImGui.GetFrameHeight()), brief: true);
    }

    private void DrawPads(float width)
    {
        var none = deck.Cues.Count == 0;
        var height = none ? ImGui.GetFrameHeight() * 2f + ImGui.GetStyle().ItemSpacing.Y : pads.HeightOfPads(width, SmallestPad);
        using var held = ImRaii.Child("pads", new Vector2(width, height), false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!held)
        {
            return;
        }

        if (none)
        {
            Kit.MutedWrapped(WritesCues
                ? "No cues yet. New cue makes one."
                : $"No cues yet. Write them in Light ({Shortcuts.LabelOf(StudioCommand.LightWorkspace)}).");
            return;
        }

        pads.DrawPads(SmallestPad);
    }

    private void DrawMaster(bool roomy)
    {
        using (ImRaii.Group())
        {
            using (ImRaii.Group())
            {
                show.DrawStopAll(roomy);
                ImGui.SameLine();
                show.DrawReset(roomy);
                ImGui.SameLine();
                pads.DrawFade();

                pads.DrawKeys();
                ImGui.SameLine();
                pads.DrawMacros();
                if (WritesCues)
                {
                    ImGui.SameLine();
                    pads.DrawNewCue(roomy);
                }

                ImGui.SameLine();
                if (Kit.IconButton(FontAwesomeIcon.ExternalLinkAlt, $"Open {pads.Title} as a window", bare: true))
                {
                    host.Float(pads);
                }
            }

            ImGui.SameLine(0f, Kit.Scaled(12f));
            show.DrawBlackout(new Vector2(Kit.Scaled(roomy ? 88f : 46f), ImGui.GetFrameHeight() * 2f + ImGui.GetStyle().ItemSpacing.Y));
        }

        masterWidth = ImGui.GetItemRectSize().X;
    }
}
