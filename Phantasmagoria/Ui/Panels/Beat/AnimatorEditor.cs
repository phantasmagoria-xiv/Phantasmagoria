using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Beat;

// How the selected lights, or all the lights of one group, change with time: one animation shared by them all.
internal sealed class AnimatorEditor(Workbench bench, ClubKit club)
{
    private const float FastestRate = LightChoreography.FastestColourCycle;
    private const float UsualDepth = 0.7f;
    private const int MostCellsShown = 64;

    private static readonly LightAnimationKind[] Kinds = Enum.GetValues<LightAnimationKind>();
    private static readonly string[] KindNames = [.. Kinds.Select(NameOf)];
    private static readonly string[] PatternNames = ["Alternate: every other light", "Checker: like a chessboard", "Wave: a swell that travels", "Random: lots drawn each step"];

    private string? group;
    private int targets;

    public void Draw()
    {
        var scene = bench.Scene;
        var lights = ChooseLights(scene);
        if (lights.Count == 0)
        {
            Kit.MutedWrapped("Select lights in the outliner, or choose a group of lights above, to give them an animation.");
            return;
        }

        var animation = lights[0].Animation;
        var edited = animation;
        string? changed;
        using (ImRaii.Disabled(!club.CanEdit))
        using (var grid = new PropertyGrid("animator"))
        {
            if (!grid.Shown)
            {
                return;
            }

            changed = DrawControls(ref edited, lights.Count);
        }

        if (changed is not null && edited != animation)
        {
            var gesture = $"animator {changed} {targets} {bench.Selection.Changes}";
            _ = group is { } wholeGroup ? club.AnimateGroup(wholeGroup, edited, gesture) : club.Animate([.. lights.Select(light => light.Id)], edited, gesture);
        }

        DrawCautions(edited, lights);
        DrawPreview(lights);
    }

    private IReadOnlyList<SceneLight> ChooseLights(Scene scene)
    {
        var chosen = bench.Selection.All;
        var selected = scene.Lights.Where(light => chosen.Contains(light.Id)).ToArray();
        var groups = scene.Lights.Select(light => light.Group).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        if (group is not null && !groups.Contains(group))
        {
            group = null;
        }

        var selectionName = selected.Length == 1 ? "The selected light" : $"The selected lights ({selected.Length})";
        ImGui.SetNextItemWidth(-float.Epsilon);
        using (var combo = ImRaii.Combo("##lights", group is null ? selectionName : $"Group {group}"))
        {
            if (combo)
            {
                if (ImGui.Selectable(selectionName, group is null))
                {
                    (group, targets) = (null, targets + 1);
                }

                foreach (var candidate in groups)
                {
                    if (ImGui.Selectable($"Group {candidate}", candidate == group))
                    {
                        (group, targets) = (candidate, targets + 1);
                    }
                }
            }
        }

        Kit.Tip("Whose animation this is. Every light named here is given the same animation.");
        return group is { } wholeGroup ? [.. scene.Lights.Where(light => light.Group == wholeGroup)] : selected;
    }

    private string? DrawControls(ref LightAnimation animation, int lights)
    {
        string? changed = null;
        var kind = Math.Max(Array.IndexOf(Kinds, animation.Kind), 0);
        PropertyGrid.Row("Animation");
        if (ImGui.Combo("##kind", ref kind, KindNames, KindNames.Length))
        {
            animation = Becoming(animation, Kinds[kind]);
            changed = "kind";
        }

        if (animation.Kind == LightAnimationKind.Steady)
        {
            return changed;
        }

        var (rate, every) = (animation.CyclesPerSecond, animation.Every);
        var once = animation.RunsOverAGroup ? "the lights step on by one" : "it comes round";
        var fastest = animation.Kind is LightAnimationKind.Flicker or LightAnimationKind.Pulse or LightAnimationKind.Strobe
            ? LightAnimator.MaximumBrightnessCyclesPerSecond
            : FastestRate;
        changed = Cadences.Draw(ref rate, ref every, fastest, once, club.Tempo is not null) ?? changed;
        animation = animation with { CyclesPerSecond = rate, Every = every };

        var (depth, phase) = (animation.Depth, animation.Phase);
        if (animation.Kind != LightAnimationKind.ColourCycle)
        {
            PropertyGrid.Row("Depth", "How far the lights dim: at 1 they go fully dark, at 0 nothing shows.");
            if (ImGui.SliderFloat("##depth", ref depth, 0f, 1f, "%.2f"))
            {
                changed = "depth";
            }
        }

        PropertyGrid.Row("Phase", "Where in its cycle it starts.");
        if (ImGui.SliderFloat("##phase", ref phase, 0f, 0.999f, "%.2f"))
        {
            changed = "phase";
        }

        animation = animation with { Depth = depth, Phase = phase };
        changed = animation.Kind switch
        {
            LightAnimationKind.Chase => DrawChase(ref animation, lights),
            LightAnimationKind.Pattern => DrawPattern(ref animation),
            LightAnimationKind.Strobe => DrawStrobe(ref animation),
            _ => null,
        } ?? changed;
        return changed;
    }

    private static string? DrawChase(ref LightAnimation animation, int lights)
    {
        string? changed = null;
        var (width, bounces) = (animation.Width > 0f ? animation.Width : 1f, animation.Bounces);
        PropertyGrid.Row("Width", "How many lights are lit at once as the chase runs.");
        if (ImGui.SliderFloat("##width", ref width, 1f, Math.Clamp(lights, 2f, LightAnimation.WidestChase), "%.1f"))
        {
            changed = "width";
        }

        PropertyGrid.Row("Bounces", "Runs to the end and back, instead of round again from the start.");
        if (ImGui.Checkbox("##bounces", ref bounces))
        {
            changed = "bounces";
        }

        animation = animation with { Width = width == 1f && animation.Width == 0f ? 0f : width, Bounces = bounces };
        return DrawOverTheGroup(ref animation) ?? changed;
    }

    private static string? DrawPattern(ref LightAnimation animation)
    {
        string? changed = null;
        var pattern = (int)animation.Pattern;
        PropertyGrid.Row("Pattern");
        if (ImGui.Combo("##pattern", ref pattern, PatternNames, PatternNames.Length))
        {
            changed = "pattern";
        }

        var seed = unchecked((int)animation.Seed);
        if ((LightPattern)pattern == LightPattern.Random)
        {
            PropertyGrid.Row("Seed", "Every guest draws the same lots from it. Another seed gives another run of lots.");
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - Kit.IconButtonWidth - ImGui.GetStyle().ItemSpacing.X);
            if (ImGui.InputInt("##seed", ref seed, 0, 0))
            {
                changed = "seed";
            }

            ImGui.SameLine();
            if (Kit.IconButton(FontAwesomeIcon.Dice, "Another seed"))
            {
                seed = Random.Shared.Next();
                changed = "seed";
            }
        }

        animation = animation with { Pattern = (LightPattern)pattern, Seed = unchecked((uint)seed) };
        return DrawOverTheGroup(ref animation) ?? changed;
    }

    private static string? DrawOverTheGroup(ref LightAnimation animation)
    {
        string? changed = null;
        var (around, hard) = (animation.Around, animation.HardEdged);
        PropertyGrid.Row("Around", "Takes the group as a ring, in order around its centre, instead of as a line from one end to the other.");
        if (ImGui.Checkbox("##around", ref around))
        {
            changed = "around";
        }

        PropertyGrid.Row("Hard edged", "Lights snap on and off instead of fading. This is flashing: only guests who allow flashing see it, and the rest see the fade.");
        if (ImGui.Checkbox("##hard", ref hard))
        {
            changed = "hard";
        }

        animation = animation with { Around = around, HardEdged = hard };
        return changed;
    }

    private static string? DrawStrobe(ref LightAnimation animation)
    {
        var duty = animation.Duty > 0f ? animation.Duty : 0.5f;
        PropertyGrid.Row("On for", "Part of each cycle the light is on.");
        if (!ImGui.SliderFloat("##duty", ref duty, LightAnimation.ShortestDuty, LightAnimation.LongestDuty, "%.2f"))
        {
            return null;
        }

        animation = animation with { Duty = duty };
        return "duty";
    }

    private static void DrawCautions(LightAnimation animation, IReadOnlyList<SceneLight> lights)
    {
        if (animation.RunsOverAGroup && lights.Any(light => light.Group is null))
        {
            Kit.Notice(FontAwesomeIcon.InfoCircle, "A chase or pattern runs over the lights of one group. Lights in no group each run alone: group them in the inspector.", Palette.Caution);
        }

        if (animation.Flashes)
        {
            Kit.Notice(
                FontAwesomeIcon.ExclamationTriangle,
                "This is flashing. Only guests who allow flashing see it as written; everyone else sees a softened version, and the flash limiter holds it to a safe rate for all.",
                Palette.Caution);
        }
    }

    // The lights in the order a chase or pattern takes them, as they play now. Drawn softened whatever the viewer allows,
    // so the studio itself never flashes.
    private void DrawPreview(IReadOnlyList<SceneLight> lights)
    {
        var shown = lights
            .Select(light => (Light: light, Place: club.PlaceOf(light.Id)))
            .OrderBy(part => part.Place.Place)
            .Take(MostCellsShown)
            .ToArray();
        var gap = Kit.Scaled(3f);
        var width = ImGui.GetContentRegionAvail().X;
        var cell = MathF.Min(Kit.Scaled(26f), (width - gap * (shown.Length - 1)) / shown.Length);
        var size = new Vector2(width, Kit.Scaled(24f));
        var corner = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);
        Kit.Tip("The lights in the order the animation takes them, as they play now. A notch marks the other colour of a checker. Strobes and hard edges are shown softened here.");
        if (cell < 1f)
        {
            return;
        }

        var canvas = ImGui.GetWindowDrawList();
        var (tempo, seconds) = (club.Tempo, club.Seconds);
        for (var index = 0; index < shown.Length; index++)
        {
            var (light, place) = shown[index];
            var look = LightChoreography.LookOf(light, LightAnimator.SeedOf(light.Id), place, tempo, seconds, flashingGranted: false);
            var level = light.Look.Intensity > 0f ? Math.Clamp(look.Intensity / light.Look.Intensity, 0f, 1f) : 0f;
            var near = corner + new Vector2(index * (cell + gap), 0f);
            var far = near + new Vector2(cell, size.Y);
            var colour = Vector3.Clamp(look.Color, Vector3.Zero, Vector3.One) * (0.12f + 0.88f * level);
            canvas.AddRectFilled(near, far, Palette.Packed(new Vector4(colour, 1f)), Kit.Scaled(3f));
            canvas.AddRect(near, far, Palette.Packed(Palette.Border), Kit.Scaled(3f));
            if (place.Cell == 1)
            {
                canvas.AddRectFilled(new Vector2(near.X + cell * 0.3f, far.Y - Kit.Scaled(3f)), new Vector2(far.X - cell * 0.3f, far.Y), Palette.Packed(Palette.Muted));
            }
        }
    }

    // A kind first chosen is given a rate and a depth that show, so the lights do something at once.
    private static LightAnimation Becoming(LightAnimation animation, LightAnimationKind kind) => animation with
    {
        Kind = kind,
        CyclesPerSecond = animation.CyclesPerSecond > 0f ? animation.CyclesPerSecond : 1f,
        Depth = animation.Depth > 0f ? animation.Depth : UsualDepth,
    };

    private static string NameOf(LightAnimationKind kind) => kind switch
    {
        LightAnimationKind.Steady => "Steady",
        LightAnimationKind.Flicker => "Flicker",
        LightAnimationKind.Pulse => "Pulse",
        LightAnimationKind.ColourCycle => "Colour cycle",
        LightAnimationKind.Chase => "Chase: one after another",
        LightAnimationKind.Pattern => "Pattern: the group together",
        LightAnimationKind.Strobe => "Strobe (flashing)",
        _ => kind.ToString(),
    };
}
