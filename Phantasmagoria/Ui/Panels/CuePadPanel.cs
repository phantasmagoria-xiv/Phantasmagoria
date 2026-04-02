using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// The cues of the stage as pads to fire, with the controls that bring the whole stage back.
internal sealed class CuePadPanel(CueDeck deck, ShowMaster master, CueFocus focus, IKeyState keys, Func<bool> studioHasFocus, Action showTimeline) : IStudioPanel
{
    private const float SmallestPad = 132f;
    private const float LargestPad = 236f;
    private const float PadHeight = 74f;
    private const float PadGap = 8f;
    private const int LabelBytes = CueLimits.LongestLabel * 4;
    private const string PadMenu = "pad-menu";

    private readonly PadKeyListener padKeys = new();
    private bool numberKeysFire = true;
    private int lastHeardOnFrame;
    private string newLabel = string.Empty;

    public string Title => "Cue pad";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Th;

    public PanelHome Home => PanelHome.Below;

    public void Draw()
    {
        var cues = deck.Cues;
        var playing = deck.Playing;
        HearNumberKeys(cues);
        DrawMaster(cues);
        DrawStanding();

        if (cues.Count == 0)
        {
            Kit.EmptyState(
                FontAwesomeIcon.Th,
                "No cues yet",
                "A cue is a timed change to the lights, the furnishings and the sky, fired for everyone here at the same moment. Make one with New cue, then give it tracks in the Timeline panel.");
            return;
        }

        using var pads = ImRaii.Child("pads", Vector2.Zero, false);
        if (pads)
        {
            DrawPads(cues, playing);
        }
    }

    private void HearNumberKeys(IReadOnlyList<Cue> cues)
    {
        var wasShownLastFrame = ImGui.GetFrameCount() - lastHeardOnFrame <= 1;
        lastHeardOnFrame = ImGui.GetFrameCount();
        var listening = wasShownLastFrame && numberKeysFire && deck.CanFire && studioHasFocus() && !ImGui.GetIO().WantTextInput;
        foreach (var pad in padKeys.Heard(IsDown, listening))
        {
            if (pad < cues.Count)
            {
                deck.Fire(cues[pad].Id);
            }
        }
    }

    private bool IsDown(int key) => key switch
    {
        Shortcuts.ControlKey => ImGui.GetIO().KeyCtrl,
        Shortcuts.ShiftKey => ImGui.GetIO().KeyShift,
        PadKeys.AltKey => ImGui.GetIO().KeyAlt,
        _ => keys.IsVirtualKeyValid(key) && keys[key],
    };

    private void DrawMaster(IReadOnlyList<Cue> cues)
    {
        var whyNotRelease = master.WhyNotRelease;
        if (Kit.IconTextButton(FontAwesomeIcon.Stop, "Stop all", "Cut straight back to the stage as it is dressed, for everyone.", whyNotRelease, Palette.Bad))
        {
            master.StopAll();
        }

        Kit.NextInRow(Kit.IconTextButtonWidth(FontAwesomeIcon.History, "Reset to base") + Kit.Scaled(70f));
        if (Kit.IconTextButton(FontAwesomeIcon.History, "Reset to base", "Every cue lets go, and the stage fades back to how it is dressed over the time beside this.", whyNotRelease))
        {
            master.ResetToBase();
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(Kit.Scaled(62f));
        var fade = master.FadeSeconds;
        if (ImGui.DragFloat("##fade", ref fade, 0.05f, 0f, ShowMaster.LongestFadeSeconds, "%.1f s"))
        {
            master.FadeSeconds = fade;
        }

        Kit.Tip("The fade used by Reset to base and by a pad's Stop with fade.");

        Kit.RowDivider();
        DrawBlackout();
        Kit.RowDivider();

        Kit.NextInRow(Kit.IconTextButtonWidth(FontAwesomeIcon.Plus, "New cue"));
        var whyNotAdd = deck.WhyNotEdit ?? (cues.Count >= CueLimits.Cues ? $"A stage holds at most {CueLimits.Cues} cues." : null);
        if (Kit.IconTextButton(FontAwesomeIcon.Plus, "New cue", "Add an empty cue and open it in the timeline.", whyNotAdd) && deck.Add($"Cue {cues.Count + 1}") is { } added)
        {
            EditInTimeline(added);
        }

        Kit.NextInRow(Kit.IconButtonWidth);
        if (Kit.IconButton(
                FontAwesomeIcon.Keyboard,
                numberKeysFire
                    ? "The number keys fire the first ten pads while the studio has focus and nothing is being typed. Click to switch that off."
                    : "The number keys do not fire pads. Click to let 1 to 9 and 0 fire the first ten.",
                lit: numberKeysFire))
        {
            numberKeysFire = !numberKeysFire;
        }
    }

    private void DrawBlackout()
    {
        var isDark = master.IsDark;
        var label = isDark ? "Lights up" : "Blackout";
        Kit.NextInRow(Kit.IconTextButtonWidth(FontAwesomeIcon.Moon, label));
        if (Kit.IconTextButton(isDark ? FontAwesomeIcon.Sun : FontAwesomeIcon.Moon, label, ShowMaster.BlackoutTip(isDark), master.WhyNoBlackout, fill: Palette.Faded(isDark ? Palette.Caution : Palette.Bad, 0.5f)))
        {
            master.BlackoutOrLightsUp();
        }
    }

    private void DrawStanding()
    {
        if (deck.IsRehearsing)
        {
            Kit.Icon(FontAwesomeIcon.Eye, Palette.Caution);
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Palette.Caution, "Rehearsing: only you see this.");
            ImGui.SameLine();
            if (ImGui.SmallButton("End rehearsal"))
            {
                deck.EndRehearsal();
            }
        }

        if (deck.WhyNotFire is { } whyNot)
        {
            Kit.Notice(FontAwesomeIcon.InfoCircle, deck.CanEdit ? $"{whyNot} Right-click a pad to rehearse it for yourself." : whyNot, Palette.Caution);
        }
        else if (deck.Notice is { } notice)
        {
            Kit.Muted(notice);
        }
    }

    private void DrawPads(IReadOnlyList<Cue> cues, IReadOnlyList<PlayingCue> playing)
    {
        var gap = Kit.Scaled(PadGap);
        var grid = PadGrid.For(cues.Count, ImGui.GetContentRegionAvail().X, Kit.Scaled(SmallestPad), Kit.Scaled(LargestPad), gap);
        var size = new Vector2(grid.PadWidth, Kit.Scaled(PadHeight));
        var origin = ImGui.GetCursorPos();
        for (var index = 0; index < cues.Count; index++)
        {
            var (column, row) = grid.CellOf(index);
            ImGui.SetCursorPos(origin + new Vector2(column * (size.X + gap), row * (size.Y + gap)));
            DrawPad(index, cues[index], StateOf(playing, cues[index].Id), size);
        }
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
            Kit.Tip(whyNot ?? "Click to fire for everyone here. Right-click for more.");
        }

        PaintPad(index, cue, state, corner, size, hovered, held, canFire: whyNot is null);
        DrawPadMenu(cue, state);
    }

    private void PaintPad(int index, Cue cue, PlayingCue? state, Vector2 corner, Vector2 size, bool hovered, bool held, bool canFire)
    {
        var canvas = ImGui.GetWindowDrawList();
        var far = corner + size;
        var rounding = Kit.Scaled(6f);
        var tint = state?.State switch
        {
            PlayState.Waiting => Palette.Caution,
            PlayState.Running => Palette.Accent,
            PlayState.Holding => Palette.Good,
            PlayState.Releasing => Palette.Muted,
            _ => Palette.Border,
        };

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
        if (numberKeysFire && PadKeys.NameFor(index) is { } key)
        {
            var box = new Vector2(ImGui.GetFontSize() * 1.15f, ImGui.GetFontSize() * 1.15f);
            canvas.AddRectFilled(corner + padding, corner + padding + box, Palette.Packed(Palette.Pressed), Kit.Scaled(3f));
            canvas.AddText(corner + padding + (box - ImGui.CalcTextSize(key)) / 2f, Palette.Packed(Palette.Muted), key);
            left += box.X + Kit.Scaled(6f);
        }

        canvas.AddText(new Vector2(left, corner.Y + padding.Y), Palette.Packed(ink), cue.Label);
        var facts = cue.Tracks.Count == 1 ? $"{CueTargetNames.Clock(cue.DurationMs)} · 1 track" : $"{CueTargetNames.Clock(cue.DurationMs)} · {cue.Tracks.Count} tracks";
        canvas.AddText(new Vector2(corner.X + padding.X, corner.Y + padding.Y + ImGui.GetFontSize() * 1.45f), Palette.Packed(Palette.Muted), facts);

        var standing = state switch
        {
            { State: PlayState.Waiting } => "WAITING",
            { State: PlayState.Running } running => $"RUNNING  {running.ElapsedMs / 1000f:0.0} / {running.DurationMs / 1000f:0.0} s",
            { State: PlayState.Holding } => "HOLDING",
            { State: PlayState.Releasing } => "RELEASING",
            _ => string.Empty,
        };
        canvas.AddText(new Vector2(corner.X + padding.X, far.Y - padding.Y - ImGui.GetFontSize()), Palette.Packed(state is null ? Palette.Muted : tint), standing);
        canvas.PopClipRect();

        canvas.AddRect(corner, far, Palette.Packed(state is null && hovered && canFire ? Palette.Faded(Palette.Accent, 0.6f) : tint), rounding, ImDrawFlags.None, state is null ? 1f : MathF.Max(1.5f, Kit.Scaled(1.5f)));
        if (focus.Cue == cue.Id)
        {
            var notch = Kit.Scaled(10f);
            canvas.AddTriangleFilled(new Vector2(far.X - notch - rounding, corner.Y), new Vector2(far.X - rounding, corner.Y), new Vector2(far.X - rounding, corner.Y + notch), Palette.Packed(Palette.Accent));
        }
    }

    private void DrawPadMenu(Cue cue, PlayingCue? state)
    {
        using var menu = ImRaii.ContextPopupItem(PadMenu);
        if (!menu)
        {
            return;
        }

        if (ImGui.IsWindowAppearing())
        {
            newLabel = cue.Label;
        }

        using (ImRaii.Disabled(!deck.CanEdit))
        {
            ImGui.SetNextItemWidth(Kit.Scaled(200f));
            var entered = ImGui.InputText("##label", ref newLabel, LabelBytes, ImGuiInputTextFlags.EnterReturnsTrue);
            if (entered || ImGui.IsItemDeactivatedAfterEdit())
            {
                deck.Rename(cue.Id, newLabel);
            }

            if (entered)
            {
                ImGui.CloseCurrentPopup();
            }
        }

        Kit.Tip(deck.WhyNotEdit ?? "The name on the pad. Enter keeps it.");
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

        if (ImGui.MenuItem("Rehearse: only you see it", string.Empty, false, deck.CanEdit))
        {
            deck.Rehearse(cue.Id);
        }

        ImGui.Separator();
        if (ImGui.MenuItem("Edit in the timeline"))
        {
            EditInTimeline(cue.Id);
        }

        if (ImGui.MenuItem("Duplicate", string.Empty, false, deck.CanEdit && deck.Cues.Count < CueLimits.Cues) && deck.Duplicate(cue.Id) is { } copy)
        {
            focus.Cue = copy;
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

    private static PlayingCue? StateOf(IReadOnlyList<PlayingCue> playing, Guid cue)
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
