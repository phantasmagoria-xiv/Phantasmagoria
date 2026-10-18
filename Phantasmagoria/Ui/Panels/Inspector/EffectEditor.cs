using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Effects;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// How the chosen effects are drawn: tinted, faded, sized, turned, paced and when they play. With several chosen, a change
// to one setting is made on them all and the rest of what sets them apart is kept.
internal sealed class EffectEditor(Workbench bench)
{
    private const float EvenWithin = 0.0005f;
    private const double RecolourRestsAfter = 0.4;

    private static readonly (EffectPlayback Playback, string Name, string Tip)[] Playbacks =
    [
        (EffectPlayback.Loop, "Loop", "Over and over, in step for every guest."),
        (EffectPlayback.Hold, "Once", "Once when it appears, then finishes or lingers."),
        (EffectPlayback.OnCue, "On cue", "Unseen until a cue fires it, then plays once."),
    ];

    [Flags]
    private enum Rows
    {
        Presets = 1,
        Tint = 2,
        Opacity = 4,
        Size = 8,
        Speed = 16,
        All = Presets | Tint | Opacity | Size | Speed,
    }
    private bool sizeEvenly = true;
    private int sizeDecidedFor = -1;
    private (Vector3 Tint, Vector3 Colour, float Brightness) tintShown = (Vector3.One, Vector3.One, 1f);
    private (Vector3 Colour, double At, int For)? pendingRecolour;

    // A tint, over its recolour if it has one, shown as a colour: a brightened one at full strength, so the swatch keeps its hue.
    public static Vector4 Swatch(EffectLook look) =>
        Swatch(look.Recolour is { } recolour ? recolour * look.Tint : look.Tint, look.Opacity);

    private static Vector4 Swatch(Vector3 tint, float opacity) =>
        new(EffectTint.Split(tint) is var (colour, brightness) && brightness > 1f ? colour : tint, MathF.Max(opacity, 0.25f));

    // A row of preset swatches, the lit one outlined. Gives back the one clicked this frame.
    public static EffectLookPreset? Presets(IEnumerable<EffectLookPreset> presets, EffectLookPreset? lit)
    {
        EffectLookPreset? picked = null;
        var side = ImGui.GetFrameHeight();
        var first = true;
        foreach (var preset in presets)
        {
            if (!first)
            {
                Kit.NextInRow(side);
            }

            first = false;
            var corner = ImGui.GetCursorScreenPos();
            var look = preset.On(EffectLook.Plain);
            if (ImGui.ColorButton($"##{preset.Name}", Swatch(look), ImGuiColorEditFlags.NoTooltip | ImGuiColorEditFlags.NoDragDrop | ImGuiColorEditFlags.AlphaPreviewHalf, new Vector2(side)))
            {
                picked = preset;
            }

            Kit.Tip($"{preset.Name}\n{preset.Tip}");
            if (preset == lit)
            {
                ImGui.GetWindowDrawList().AddRect(corner - new Vector2(Kit.Scaled(2f)), corner + new Vector2(side + Kit.Scaled(2f)), Palette.Packed(Palette.Accent), Kit.Scaled(3f), ImDrawFlags.None, Kit.Scaled(2f));
            }
        }

        return picked;
    }

    public void Draw()
    {
        var ids = bench.Selection.All.ToHashSet();
        if (bench.Scene.EffectsOf(ids) is not { } chosen)
        {
            return;
        }

        var effect = chosen.First;
        if (chosen.Count == 1)
        {
            ImGui.TextWrapped(bench.Effects?.NameOf(effect.Path) ?? effect.Path);
            Kit.Tip("From the game's data.");
            Kit.MutedWrapped(effect.Path);
            Kit.Tip("The game file it plays. The look never changes it.");
        }

        using (var grid = new PropertyGrid("effect"))
        {
            if (grid.Shown)
            {
                DrawLook(ids, chosen, Rows.All);
                DrawTurn(ids, chosen);
                DrawPlayback(ids, chosen);
            }
        }

        if (Kit.IconTextButton(
                FontAwesomeIcon.Undo,
                "Back to the game's look",
                "Clears tint, recolour, fade, size and speed. Turn and playback stay.",
                chosen.AnyHasALook ? null : "Already as the game draws it."))
        {
            bench.Apply(scene => scene.Relooked(ids, _ => EffectLook.Plain));
        }
    }

    // For the card of the selection: the ready-made looks, the size, how solid it is, and when it plays.
    public void DrawShort(bool brief)
    {
        var ids = bench.Selection.All.ToHashSet();
        if (bench.Scene.EffectsOf(ids) is not { } chosen)
        {
            return;
        }

        using var grid = new PropertyGrid("effect");
        if (grid.Shown)
        {
            DrawLook(ids, chosen, Rows.Presets | Rows.Size | Rows.Opacity);
            if (!brief)
            {
                DrawPlayback(ids, chosen);
            }
        }
    }

    private void DrawLook(IReadOnlySet<Guid> ids, EffectsChosen chosen, Rows rows)
    {
        var look = chosen.First.Drawn;
        if (rows.HasFlag(Rows.Presets))
        {
            var lit = chosen.MixedTint || chosen.MixedOpacity || chosen.MixedSpeed ? null : EffectLookPreset.Matching(look);
            PropertyGrid.Row("Presets", "Ready-made tints, fades and paces. Size stays.");
            if (Presets(EffectLookPreset.All, lit) is { } preset)
            {
                bench.Apply(scene => scene.Relooked(ids, preset.On));
            }
        }

        var after = rows.HasFlag(Rows.Tint) ? DrawTint(look, chosen) : look;
        if (rows.HasFlag(Rows.Opacity))
        {
            PropertyGrid.Row("Opacity", "100% is as solid as the game draws it.");
            var opacity = look.Opacity * 100f;
            if (ImGui.SliderFloat("##opacity", ref opacity, 0f, 100f, chosen.MixedOpacity ? "Mixed" : "%.0f%%"))
            {
                after = after with { Opacity = opacity / 100f };
            }
        }

        if (rows.HasFlag(Rows.Size) && DrawSize(look.Size, chosen.MixedSize) is { } size)
        {
            after = after with { Size = size };
        }

        if (rows.HasFlag(Rows.Speed))
        {
            PropertyGrid.Row("Speed", "A quarter to three times its own pace.");
            var speed = look.Speed;
            if (ImGui.SliderFloat("##speed", ref speed, EffectLook.SlowestSpeed, EffectLook.FastestSpeed, chosen.MixedSpeed ? "Mixed" : "%.2fx"))
            {
                after = after with { Speed = speed };
            }
        }

        if (after != look)
        {
            var kept = after.Clamped();
            bench.Apply(scene => scene.Relooked(ids, each => each.Carrying(look, kept)), gesture: $"effect look {bench.Selection.Changes}");
        }
    }

    private EffectLook DrawTint(EffectLook look, EffectsChosen chosen)
    {
        var after = look;
        var (colour, brightness) = ColourOf(look.Tint);
        PropertyGrid.Row(
            "Tint",
            "Multiplies its own colours, so can't add new ones: recolour for that.");
        var recoloured = ImGui.ColorEdit3("##tint", ref colour, chosen.MixedTint ? ImGuiColorEditFlags.NoInputs : ImGuiColorEditFlags.None);
        if (chosen.MixedTint)
        {
            ImGui.SameLine();
            Kit.Muted("Mixed");
        }

        PropertyGrid.Row("Brightness", "100% is its own brightness, up to twice that.");
        var percent = brightness * 100f;
        if (ImGui.SliderFloat("##brightness", ref percent, 0f, EffectLook.BrightestTint * 100f, chosen.MixedTint ? "Mixed" : "%.0f%%") || recoloured)
        {
            tintShown = (EffectTint.Joined(colour, percent / 100f), colour, percent / 100f);
            after = after with { Tint = tintShown.Tint };
        }

        return DrawRecolour(after, chosen.MixedRecolour);
    }

    // Each recolour is a file of its own, made and served before it shows, so a colour is taken once the picker rests
    // rather than at every step of a drag. Turned on, it takes the tint's colour, leaving the tint its brightness.
    private EffectLook DrawRecolour(EffectLook look, bool mixed)
    {
        PropertyGrid.Row(
            "Recolour",
            "Redraws it in this colour, keeping light and shade. Needs Penumbra. Shows after a moment.");
        var on = look.Recolour is not null;
        if (ImGui.Checkbox("##recolour", ref on))
        {
            pendingRecolour = null;
            var (colour, brightness) = ColourOf(look.Tint);
            return on ? look with { Recolour = colour, Tint = new Vector3(brightness) } : look with { Recolour = null };
        }

        if (mixed)
        {
            ImGui.SameLine();
            Kit.Muted("Mixed");
        }

        if (look.Recolour is not { } current)
        {
            return look;
        }

        ImGui.SameLine();
        var shown = pendingRecolour is { } pending && pending.For == bench.Selection.Changes ? pending.Colour : current;
        if (ImGui.ColorEdit3("##recolourColour", ref shown, ImGuiColorEditFlags.NoInputs))
        {
            pendingRecolour = (shown, ImGui.GetTime(), bench.Selection.Changes);
        }

        if (pendingRecolour is { } waiting && waiting.For == bench.Selection.Changes && ImGui.GetTime() - waiting.At > RecolourRestsAfter)
        {
            pendingRecolour = null;
            return look with { Recolour = waiting.Colour };
        }

        return look;
    }

    // The colour and brightness last set for this tint, so a colour picked darker than white stays as it was picked.
    private (Vector3 Colour, float Brightness) ColourOf(Vector3 tint) =>
        tintShown.Tint == tint ? (tintShown.Colour, tintShown.Brightness) : EffectTint.Split(tint);

    // An effect sized more one way than another keeps its shape until its size is dragged. Gives the size set this frame.
    private Vector3? DrawSize(Vector3 size, bool mixed)
    {
        if (sizeDecidedFor != bench.Selection.Changes)
        {
            (sizeDecidedFor, sizeEvenly) = (bench.Selection.Changes, MathF.Abs(size.X - size.Y) <= EvenWithin && MathF.Abs(size.X - size.Z) <= EvenWithin);
        }

        PropertyGrid.Row("Size", "Compared to the game's. Shows the next time it starts.");
        var checkboxWidth = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X;
        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X - checkboxWidth, 1f));
        Vector3? changed = null;
        if (sizeEvenly)
        {
            var even = size.X;
            if (ImGui.SliderFloat("##size", ref even, EffectLook.SmallestSize, EffectLook.LargestSize, mixed ? "Mixed" : "%.2f", ImGuiSliderFlags.Logarithmic))
            {
                changed = new Vector3(even);
            }
        }
        else if (ImGui.DragFloat3("##size", ref size, 0.01f, EffectLook.SmallestSize, EffectLook.LargestSize, mixed ? "Mixed" : "%.2f"))
        {
            changed = size;
        }

        ImGui.SameLine(0f, ImGui.GetStyle().ItemInnerSpacing.X);
        ImGui.Checkbox("##evenly", ref sizeEvenly);
        Kit.Tip("Size evenly. Untick to stretch one way.");
        return changed;
    }

    private void DrawTurn(IReadOnlySet<Guid> ids, EffectsChosen chosen)
    {
        var orientation = Orientation.From(chosen.First.Turn);
        var degrees = new Vector3(orientation.Yaw, orientation.Pitch, orientation.Roll);
        PropertyGrid.Row("Turn", "Turn, tilt and roll, in degrees. Each turns where it stands.");
        if (ImGui.DragFloat3("##turn", ref degrees, 0.5f, -180f, 180f, chosen.MixedTurn ? "Mixed" : "%.1f°"))
        {
            var turn = new Orientation(degrees.X, degrees.Y, degrees.Z).ToQuaternion();
            bench.Apply(scene => scene.Faced(ids, turn), gesture: $"effect turn {bench.Selection.Changes}");
        }
    }

    private void DrawPlayback(IReadOnlySet<Guid> ids, EffectsChosen chosen)
    {
        var playback = chosen.First.Playback;
        PropertyGrid.Row("Plays");
        var shown = chosen.MixedPlayback ? "Mixed" : Playbacks.First(choice => choice.Playback == playback).Name;
        using var combo = ImRaii.Combo("##plays", shown);
        if (!combo)
        {
            return;
        }

        foreach (var (choice, name, tip) in Playbacks)
        {
            if (ImGui.Selectable(name, !chosen.MixedPlayback && choice == playback))
            {
                bench.Apply(scene => scene.Played(ids, choice));
            }

            Kit.Tip(tip);
        }
    }
}
