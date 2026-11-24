using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Macros;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// The cues of the stage as pads to fire, with the controls that bring the whole stage back.
internal sealed class CuePadPanel(CueDeck deck, ShowMaster master, CueFocus focus, StudioLayoutStore layouts, MacroMaker macroMaker, Action openKeySettings, Action showTimeline) : IStudioPanel
{
    private const float SmallestPad = 132f;
    private const float LargestPad = 236f;
    private const float PadHeight = 74f;
    private const float PadGap = 8f;
    private const int LabelBytes = CueLimits.LongestLabel * 4;
    private const string PadMenu = "pad-menu";
    private const string MacroMenu = "macro-menu";

    private string newLabel = string.Empty;
    private (Guid Cue, int InFrame)? naming;

    public string Title => "Cue pad";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Th;

    public PanelHome Home => PanelHome.Below;

    public void Draw()
    {
        DrawMacroMaker();
        DrawMaster();
        DrawStanding();
        DrawAutomation();

        if (deck.Cues.Count == 0)
        {
            Kit.EmptyState(
                FontAwesomeIcon.Th,
                "No cues yet",
                "A cue is a timed change everyone sees at once. Make one with New cue.");
            return;
        }

        using var pads = ImRaii.Child("pads", Vector2.Zero, false);
        if (pads)
        {
            DrawPads();
        }
    }

    // The window a macro is made in. It belongs to whoever shows the pads, once a frame.
    public void DrawMacroMaker() => macroMaker.Draw();

    // Clicking away closes a pad's menu before its name box can say it was left, so a name that was typed is kept here. Escape gives the old one back.
    private void KeepTheNameLeftBehind()
    {
        if (naming is not { } named || named.InFrame == ImGui.GetFrameCount())
        {
            return;
        }

        naming = null;
        if (!ImGui.IsKeyPressed(ImGuiKey.Escape) && deck.Find(named.Cue) is { } cue && cue.Label != newLabel)
        {
            deck.Rename(named.Cue, newLabel);
        }
    }

    private void DrawMaster()
    {
        var theToolRowHasThem = layouts.Layout.Workspace == Workspace.Perform && !layouts.Layout.IsFloating(Title);
        if (!theToolRowHasThem)
        {
            var whyNotRelease = master.WhyNotRelease;
            if (Kit.IconTextButton(FontAwesomeIcon.Stop, "Stop all", "Stops every cue for everyone. The scene snaps back.", whyNotRelease, Palette.Bad))
            {
                master.StopAll();
            }

            Kit.NextInRow(Kit.IconTextButtonWidth(FontAwesomeIcon.History, "Reset to base") + Kit.Scaled(70f));
            if (Kit.IconTextButton(FontAwesomeIcon.History, "Reset to base", "Stops every cue and fades back to the built scene.", whyNotRelease))
            {
                master.ResetToBase();
            }

            ImGui.SameLine();
        }

        DrawFade();

        Kit.RowDivider();
        if (!theToolRowHasThem)
        {
            DrawBlackout();
            Kit.RowDivider();
        }

        Kit.NextInRow(Kit.IconTextButtonWidth(FontAwesomeIcon.Plus, "New cue"));
        DrawNewCue(withLabel: true);
        Kit.NextInRow(Kit.IconButtonWidth);
        DrawKeys();
        Kit.NextInRow(Kit.IconButtonWidth);
        DrawMacros();
    }

    public void DrawFade()
    {
        ImGui.SetNextItemWidth(Kit.Scaled(62f));
        var fade = master.FadeSeconds;
        if (ImGui.DragFloat("##fade", ref fade, 0.05f, 0f, ShowMaster.LongestFadeSeconds, "%.1f s"))
        {
            master.FadeSeconds = fade;
        }

        Kit.Tip("Fade time for Reset to base and Stop with fade.");
    }

    public void DrawNewCue(bool withLabel)
    {
        var cues = deck.Cues;
        var whyNotAdd = deck.WhyNotEdit ?? (cues.Count >= CueLimits.Cues ? $"A scene holds at most {CueLimits.Cues} cues." : null);
        if (Kit.IconTextOrIconButton(withLabel, FontAwesomeIcon.Plus, "New cue", "Opens it in the timeline.", whyNotAdd) && deck.Add(cues.FreshLabel()) is { } added)
        {
            EditInTimeline(added);
        }
    }

    public void DrawKeys()
    {
        var cueKeys = layouts.Layout.KeysForCues;
        if (Kit.IconButton(
                FontAwesomeIcon.Keyboard,
                cueKeys.Enabled
                    ? "Keys fire the first ten pads"
                    : "Pad keys are off",
                lit: cueKeys.Enabled))
        {
            openKeySettings();
        }
    }

    public void DrawMacros()
    {
        if (Kit.IconButton(FontAwesomeIcon.Terminal, "Hotbar macros for Blackout, Stop all and Reset to base"))
        {
            ImGui.OpenPopup(MacroMenu);
        }

        DrawMacroMenu();
    }

    private void DrawMacroMenu()
    {
        using var menu = ImRaii.Popup(MacroMenu);
        if (!menu)
        {
            return;
        }

        if (ImGui.MenuItem("Macro for Blackout…"))
        {
            macroMaker.Offer(MacroDeed.Blackout);
        }

        if (ImGui.MenuItem("Macro for Stop all…"))
        {
            macroMaker.Offer(MacroDeed.StopAll);
        }

        if (ImGui.MenuItem("Macro for Reset to base…"))
        {
            macroMaker.Offer(MacroDeed.Reset);
        }
    }

    private void DrawBlackout()
    {
        var isDark = master.IsDark;
        var label = isDark ? "Lights on" : "Blackout";
        Kit.NextInRow(Kit.IconTextButtonWidth(FontAwesomeIcon.Moon, label));
        if (Kit.IconTextButton(isDark ? FontAwesomeIcon.Sun : FontAwesomeIcon.Moon, label, ShowMaster.BlackoutTip(isDark), master.WhyNoBlackout, fill: Palette.Faded(isDark ? Palette.Caution : Palette.Bad, 0.5f)))
        {
            master.BlackoutOrLightsUp();
        }
    }

    public void DrawStanding()
    {
        if (deck.IsRehearsing)
        {
            Kit.Icon(FontAwesomeIcon.Eye, Palette.Caution);
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Palette.Caution, "Previewing: only you see this.");
            ImGui.SameLine();
            if (ImGui.SmallButton("End preview"))
            {
                deck.EndRehearsal();
            }
        }

        if (deck.WhyNotFire is { } whyNot)
        {
            Kit.Notice(FontAwesomeIcon.InfoCircle, deck.CanEdit ? $"{whyNot} Right-click a pad to preview it privately." : whyNot, Palette.Caution);
        }
        else if (deck.Notice is { } notice)
        {
            Kit.Muted(notice);
        }
    }

    // A show scheduled on the website runs here by itself. The host can take the stage and give it back.
    public void DrawAutomation()
    {
        if (deck.Automation is not { } show)
        {
            return;
        }

        var colour = show.IsHeld ? Palette.Caution : Palette.Cool;
        Kit.Icon(show.IsHeld ? FontAwesomeIcon.HandPaper : FontAwesomeIcon.Robot, colour);
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(colour, show.Headline);
        ImGui.SameLine();
        var whyNot = deck.WhyNotFire;
        if (show.IsHeld)
        {
            if (Kit.IconTextButton(FontAwesomeIcon.Play, "Hand back", "The show carries on from its next step.", whyNot))
            {
                deck.HandBack();
            }
        }
        else if (Kit.IconTextButton(FontAwesomeIcon.HandPaper, "Take over", "Pauses the show so you run the stage by hand.", whyNot))
        {
            deck.TakeOver();
        }

        Kit.MutedWrapped(show.Describe(deck.NowMs));
    }

    // How tall the pads stand in a width, for whoever must make the room before drawing them.
    public float HeightOfPads(float width, float smallestPad = SmallestPad)
    {
        var rows = GridFor(width, smallestPad).Rows;
        return rows * Kit.Scaled(PadHeight) + Math.Max(rows - 1, 0) * Kit.Scaled(PadGap);
    }

    private PadGrid GridFor(float width, float smallestPad) =>
        PadGrid.For(deck.Cues.Count, width, Kit.Scaled(smallestPad), Kit.Scaled(LargestPad), Kit.Scaled(PadGap));

    // The pads across the width there is, in cue order. A deck short of room asks for smaller pads than the panel's.
    public void DrawPads(float smallestPad = SmallestPad)
    {
        var (cues, playing) = (deck.Cues, deck.Playing);
        var gap = Kit.Scaled(PadGap);
        var grid = GridFor(ImGui.GetContentRegionAvail().X, smallestPad);
        var size = new Vector2(grid.PadWidth, Kit.Scaled(PadHeight));
        var origin = ImGui.GetCursorPos();
        for (var index = 0; index < cues.Count; index++)
        {
            var (column, row) = grid.CellOf(index);
            ImGui.SetCursorPos(origin + new Vector2(column * (size.X + gap), row * (size.Y + gap)));
            DrawPad(index, cues[index], StateOf(playing, cues[index].Id), size);
        }

        KeepTheNameLeftBehind();
    }

    private void DrawPad(int index, Cue cue, PlayingCue? state, Vector2 size)
    {
        using var id = ImRaii.PushId(cue.Id.ToString());
        var corner = ImGui.GetCursorScreenPos();
        var pressed = ImGui.InvisibleButton("pad", size);
        var (hovered, held) = (ImGui.IsItemHovered(), ImGui.IsItemActive());
        var whyNot = deck.WhyNotFire;
        if (pressed && whyNot is null)
        {
            deck.Fire(cue.Id);
        }

        if (hovered)
        {
            var what = whyNot ?? "Click to fire for everyone. Right-click for more.";
            Kit.Tip(IsNarrow(size) ? $"{cue.Label} · {FactsOf(cue)}\n{what}" : what);
        }

        PaintPad(index, cue, state, corner, size, hovered, held, canFire: whyNot is null);
        DrawPadMenu(index, cue, state);
    }

    private void PaintPad(int index, Cue cue, PlayingCue? state, Vector2 corner, Vector2 size, bool hovered, bool held, bool canFire)
    {
        var canvas = ImGui.GetWindowDrawList();
        var far = corner + size;
        var rounding = Kit.Scaled(6f);
        var tint = TintOf(state);

        canvas.AddRectFilled(corner, far, Palette.Packed(held && canFire ? Palette.Pressed : hovered && canFire ? Palette.Lifted : Palette.Raised), rounding);
        canvas.PushClipRect(corner, far, true);
        switch (state)
        {
            case { State: PlayState.Running } running:
                var edge = corner.X + size.X * running.Progress;
                canvas.AddRectFilled(corner, new Vector2(edge, far.Y), Palette.Packed(Palette.Faded(tint, 0.3f)), rounding);
                canvas.AddLine(new Vector2(edge, corner.Y), new Vector2(edge, far.Y), Palette.Packed(tint), MathF.Max(2f, Kit.Scaled(2f)));
                break;
            case { State: PlayState.Holding }:
                canvas.AddRectFilled(corner, far, Palette.Packed(Palette.Faded(tint, 0.22f)), rounding);
                break;
            case { State: PlayState.Releasing }:
                canvas.AddRectFilled(corner, far, Palette.Packed(Palette.Faded(Palette.Good, 0.22f * HoldOf(cue.Id))), rounding);
                break;
        }

        var padding = new Vector2(Kit.Scaled(8f), Kit.Scaled(6f));
        var ink = canFire ? Palette.Text : Palette.Muted;
        var left = corner.X + padding.X;
        if (layouts.Layout.KeysForCues.NameFor(index) is { } key)
        {
            var box = new Vector2(MathF.Max(ImGui.GetFontSize() * 1.15f, ImGui.CalcTextSize(key).X + Kit.Scaled(8f)), ImGui.GetFontSize() * 1.15f);
            canvas.AddRectFilled(corner + padding, corner + padding + box, Palette.Packed(Palette.Pressed), Kit.Scaled(3f));
            canvas.AddText(corner + padding + (box - ImGui.CalcTextSize(key)) / 2f, Palette.Packed(Palette.Muted), key);
            left += box.X + Kit.Scaled(6f);
        }

        // A narrow pad has no room for its name beside its key: the name takes the line below, and the facts wait in the tooltip.
        var narrow = IsNarrow(size);
        var below = new Vector2(corner.X + padding.X, corner.Y + padding.Y + ImGui.GetFontSize() * 1.45f);
        if (narrow)
        {
            canvas.AddText(new Vector2(left, corner.Y + padding.Y), Palette.Packed(Palette.Muted), CueTargetNames.Clock(cue.DurationMs));
            canvas.AddText(below, Palette.Packed(ink), cue.Label);
        }
        else
        {
            canvas.AddText(new Vector2(left, corner.Y + padding.Y), Palette.Packed(ink), cue.Label);
            canvas.AddText(below, Palette.Packed(Palette.Muted), FactsOf(cue));
        }

        canvas.AddText(new Vector2(corner.X + padding.X, far.Y - padding.Y - ImGui.GetFontSize()), Palette.Packed(state is null ? Palette.Muted : tint), StandingOf(state, brief: narrow));
        canvas.PopClipRect();

        canvas.AddRect(corner, far, Palette.Packed(state is null && hovered && canFire ? Palette.Faded(Palette.Accent, 0.6f) : tint), rounding, ImDrawFlags.None, state is null ? 1f : MathF.Max(1.5f, Kit.Scaled(1.5f)));
        if (focus.Cue == cue.Id)
        {
            var notch = Kit.Scaled(10f);
            canvas.AddTriangleFilled(new Vector2(far.X - notch - rounding, corner.Y), new Vector2(far.X - rounding, corner.Y), new Vector2(far.X - rounding, corner.Y + notch), Palette.Packed(Palette.Accent));
        }
    }

    private static bool IsNarrow(Vector2 pad) => pad.X < Kit.Scaled(SmallestPad);

    public static string FactsOf(Cue cue) =>
        cue.Tracks.Count == 1 ? $"{CueTargetNames.Clock(cue.DurationMs)} · 1 track" : $"{CueTargetNames.Clock(cue.DurationMs)} · {cue.Tracks.Count} tracks";

    public static Vector4 TintOf(PlayingCue? state) => state?.State switch
    {
        PlayState.Waiting => Palette.Caution,
        PlayState.Running => Palette.Accent,
        PlayState.Holding => Palette.Good,
        PlayState.Releasing => Palette.Muted,
        _ => Palette.Border,
    };

    // A cue's state in a word, never by colour alone.
    public static string StandingOf(PlayingCue? state, bool brief = false) => state switch
    {
        { State: PlayState.Waiting } => "WAITING",
        { State: PlayState.Running } when brief => "RUNNING",
        { State: PlayState.Running } running => $"RUNNING  {running.ElapsedMs / 1000f:0.0} / {running.DurationMs / 1000f:0.0} s",
        { State: PlayState.Holding } => "HOLDING",
        { State: PlayState.Releasing } => "FADING OUT",
        _ => string.Empty,
    };

    private void DrawPadMenu(int index, Cue cue, PlayingCue? state)
    {
        using var menu = ImRaii.ContextPopupItem(PadMenu);
        if (!menu)
        {
            return;
        }

        if (ImGui.IsWindowAppearing())
        {
            (newLabel, naming) = (cue.Label, null);
        }

        using (ImRaii.Disabled(!deck.CanEdit))
        {
            ImGui.SetNextItemWidth(Kit.Scaled(200f));
            var entered = ImGui.InputText("##label", ref newLabel, LabelBytes, ImGuiInputTextFlags.EnterReturnsTrue);
            var typedInto = ImGui.IsItemEdited() || naming?.Cue == cue.Id;
            naming = typedInto && deck.CanEdit && !entered ? (cue.Id, ImGui.GetFrameCount()) : null;
            if (entered || ImGui.IsItemDeactivatedAfterEdit())
            {
                deck.Rename(cue.Id, newLabel);
            }

            if (entered)
            {
                ImGui.CloseCurrentPopup();
            }
        }

        Kit.Tip(deck.WhyNotEdit ?? "Pad name. Enter saves.");
        ImGui.Separator();

        if (ImGui.MenuItem("Fire", string.Empty, false, deck.CanFire))
        {
            deck.Fire(cue.Id);
        }

        var isHeld = state is not null && deck.CanFire;
        if (ImGui.MenuItem("Stop", string.Empty, false, isHeld))
        {
            deck.Stop(cue.Id);
        }

        if (ImGui.MenuItem($"Stop with a {master.FadeSeconds:0.0} s fade", string.Empty, false, isHeld))
        {
            deck.Stop(cue.Id, master.FadeMs);
        }

        if (ImGui.MenuItem("Preview (only you)", string.Empty, false, deck.CanEdit))
        {
            deck.Rehearse(cue.Id);
        }

        if (ImGui.MenuItem("Make a macro…"))
        {
            macroMaker.Offer(MacroDeed.FireCue, cue);
        }

        ImGui.Separator();
        if (ImGui.MenuItem("Edit in the timeline"))
        {
            EditInTimeline(cue.Id);
        }

        var isFull = deck.Cues.Count >= CueLimits.Cues;
        if (ImGui.MenuItem("Duplicate", string.Empty, false, deck.CanEdit && !isFull) && deck.Duplicate(cue.Id) is { } copy)
        {
            focus.Cue = copy;
        }

        Kit.Tip(isFull ? $"A scene holds at most {CueLimits.Cues} cues." : null);
        if (ImGui.MenuItem("Move earlier", string.Empty, false, deck.CanEdit && index > 0))
        {
            deck.Move(cue.Id, -1);
        }

        Kit.Tip("Pads and keys follow cue order.");
        if (ImGui.MenuItem("Move later", string.Empty, false, deck.CanEdit && index < deck.Cues.Count - 1))
        {
            deck.Move(cue.Id, 1);
        }

        using var delete = ImRaii.Menu("Delete…", deck.CanEdit);
        if (delete)
        {
            Kit.Muted($"Delete {cue.Label}?");
            using var ink = ImRaii.PushColor(ImGuiCol.Text, Palette.Bad);
            if (ImGui.MenuItem("Delete this cue"))
            {
                deck.Remove(cue.Id);
            }
        }
    }

    private void EditInTimeline(Guid cue)
    {
        focus.Cue = cue;
        showTimeline();
    }

    // How firmly a releasing cue still holds the stage, so its pad fades as the stage does.
    private float HoldOf(Guid cue) => deck.Performed.Plays.FindLast(play => play.CueId == cue)?.WeightAt(deck.NowMs) ?? 0f;

    public static PlayingCue? StateOf(IReadOnlyList<PlayingCue> playing, Guid cue)
    {
        for (var index = playing.Count - 1; index >= 0; index--)
        {
            if (playing[index].CueId == cue)
            {
                return playing[index];
            }
        }

        return null;
    }
}
