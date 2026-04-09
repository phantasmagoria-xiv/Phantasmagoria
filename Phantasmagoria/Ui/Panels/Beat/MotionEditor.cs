using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Beat;

// How the selected items move about their resting places: one motion shared by them all.
internal sealed class MotionEditor(Workbench bench, ClubKit club)
{
    private static readonly MotionKind[] Kinds = Enum.GetValues<MotionKind>();
    private static readonly string[] KindNames = ["Still", "Orbit: circle a point", "Bob: rise and fall", "Spin: turn on the spot", "Path: walk a route and back"];
    private static readonly Vector3 UsualReach = new(2f, 0f, 0f);

    public void Draw()
    {
        var scene = bench.Scene;
        var chosen = bench.Selection.All;
        var ids = scene.Furnishings.Select(item => item.Id)
            .Concat(scene.Lights.Select(item => item.Id))
            .Concat(scene.Effects.Select(item => item.Id))
            .Where(chosen.Contains)
            .ToArray();
        if (ids.Length == 0)
        {
            Kit.MutedWrapped("Select furnishings, lights or effects in the outliner to set them moving.");
            return;
        }

        Kit.Muted(bench.Facts.Describe());
        var motion = club.MotionOf(ids[0]);
        var edited = motion;
        string? changed;
        using (ImRaii.Disabled(!club.CanEdit))
        {
            using (var grid = new PropertyGrid("motion"))
            {
                if (!grid.Shown)
                {
                    return;
                }

                changed = DrawControls(ref edited, scene, ids[0]);
            }

            if (changed is not null && edited != motion)
            {
                Move(ids, edited, changed);
            }

            DrawArrangements(scene, ids, edited);
        }
    }

    private string? DrawControls(ref Motion? motion, Scene scene, Guid first)
    {
        string? changed = null;
        var kind = Math.Max(Array.IndexOf(Kinds, motion?.Kind ?? MotionKind.Still), 0);
        PropertyGrid.Row("Motion");
        if (ImGui.Combo("##kind", ref kind, KindNames, KindNames.Length))
        {
            motion = Becoming(motion, Kinds[kind]);
            changed = "kind";
        }

        if (motion is not { } moving)
        {
            return changed;
        }

        var (rate, every) = (moving.CyclesPerSecond, moving.Every);
        changed = Cadences.Draw(ref rate, ref every, Motion.FastestCyclesPerSecond, "it goes once round", club.Tempo is not null) ?? changed;

        var (phase, reversed) = (moving.Phase, moving.Reversed);
        PropertyGrid.Row("Phase", "How far through its cycle the item starts. Spread along their motion sets this for several items at once.");
        if (ImGui.SliderFloat("##phase", ref phase, 0f, 0.999f, "%.2f"))
        {
            changed = "phase";
        }

        PropertyGrid.Row("Reversed", "Runs the other way round.");
        if (ImGui.Checkbox("##reversed", ref reversed))
        {
            changed = "reversed";
        }

        moving = moving with { CyclesPerSecond = rate, Every = every, Phase = phase, Reversed = reversed };
        switch (moving.Kind)
        {
            case MotionKind.Orbit:
                var centre = moving.Centre;
                PropertyGrid.Row("Centre", "The point circled, measured from each item's resting place: east, up, south.");
                if (ImGui.DragFloat3("##centre", ref centre, 0.05f, -Motion.FarthestFromRest, Motion.FarthestFromRest, "%.2f"))
                {
                    changed = "centre";
                }

                moving = moving with { Centre = centre };
                break;

            case MotionKind.Bob:
                var height = moving.Height;
                PropertyGrid.Row("Height", "How far it rises above, and falls below, its resting place.");
                if (ImGui.DragFloat("##height", ref height, 0.01f, -Motion.FarthestFromRest, Motion.FarthestFromRest, "%.2f"))
                {
                    changed = "height";
                }

                moving = moving with { Height = height };
                break;

            case MotionKind.Path:
                changed = DrawPath(ref moving, scene, first) ?? changed;
                break;
        }

        motion = moving;
        return changed;
    }

    private string? DrawPath(ref Motion moving, Scene scene, Guid first)
    {
        string? changed = null;
        var points = moving.Points ?? [];
        for (var index = 0; index < points.Count; index++)
        {
            using var id = ImRaii.PushId(index);
            var point = points[index];
            PropertyGrid.Row($"Point {index + 1}", "A place the item walks through, measured from its resting place: east, up, south.");
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - Kit.IconButtonWidth - ImGui.GetStyle().ItemSpacing.X);
            if (ImGui.DragFloat3("##point", ref point, 0.05f, -Motion.FarthestFromRest, Motion.FarthestFromRest, "%.2f"))
            {
                points = points.SetItem(index, point);
                changed = $"point {index}";
            }

            ImGui.SameLine();
            if (Kit.IconButton(FontAwesomeIcon.Times, "Take this point out of the path", points.Count > 1 ? null : "A path needs at least one point.", bare: true))
            {
                points = points.RemoveAt(index);
                changed = "points";
                break;
            }
        }

        PropertyGrid.Row(string.Empty);
        var whyNoMore = points.Count >= Motion.MostPoints ? $"A path has at most {Motion.MostPoints} points." : null;
        if (Kit.Button("Add point", "Another point, a little beyond the last.", whyNoMore))
        {
            points = points.Add((points.Count > 0 ? points[^1] : Vector3.Zero) + UsualReach);
            changed = "points";
        }

        ImGui.SameLine();
        var whyNotHere = whyNoMore ?? (bench.PlayerPosition is null ? "Log in to a character first." : null);
        if (Kit.Button("Add point at me", "Another point, where you stand now, measured from the first selected item.", whyNotHere)
            && bench.PlayerPosition is { } here
            && PositionOf(scene, first) is { } rest)
        {
            points = points.Add(here - rest);
            changed = "points";
        }

        moving = moving with { Points = points };
        return changed;
    }

    private void DrawArrangements(Scene scene, Guid[] ids, Motion? motion)
    {
        if (motion is null)
        {
            return;
        }

        if (motion.Kind == MotionKind.Orbit)
        {
            if (Kit.Button("Orbit their middle", "Each item circles the middle of the selection, so together they turn as one ring.", ids.Length > 1 ? null : "Select more than one item.")
                && scene.CentreOf(ids.ToHashSet()) is { } middle)
            {
                OrbitAbout(scene, ids, motion, middle);
            }

            ImGui.SameLine();
            if (Kit.Button("Orbit me", "Each item circles the place where you stand now.", bench.PlayerPosition is null ? "Log in to a character first." : null)
                && bench.PlayerPosition is { } here)
            {
                OrbitAbout(scene, ids, motion, here);
            }
        }

        var whyNotSpread = ids.Length < 2 ? "Select more than one item." : ids.Any(id => club.MotionOf(id) is null) ? "Some of the selection is still." : null;
        if (Kit.Button("Spread along their motion", "The items are spaced evenly through the cycle, in the order they were added to the stage, so a ring of lanterns circles evenly.", whyNotSpread))
        {
            club.SpreadAlongTheirMotion(ids);
        }
    }

    // Level with each item, since an orbit turns about the upright.
    private void OrbitAbout(Scene scene, Guid[] ids, Motion motion, Vector3 point)
    {
        var gesture = $"orbit about {bench.Selection.Changes} {point}";
        foreach (var id in ids)
        {
            if (PositionOf(scene, id) is { } rest)
            {
                Move([id], motion with { Centre = (point - rest) with { Y = 0f } }, gesture, named: false);
            }
        }
    }

    private void Move(IReadOnlyCollection<Guid> ids, Motion? motion, string changed, bool named = true)
    {
        var gesture = named ? $"motion {changed} {bench.Selection.Changes}" : changed;
        if (!club.Move(ids, motion, gesture))
        {
            bench.Say($"Not set moving: a stage lets at most {Motion.MostMovingFurnishings} furnishings move.", isBad: true);
        }
    }

    // A kind first chosen is given a pace and a reach that show, so the items move at once.
    private static Motion? Becoming(Motion? motion, MotionKind kind)
    {
        if (kind == MotionKind.Still)
        {
            return null;
        }

        var paced = motion ?? new Motion(kind, CyclesPerSecond: 0.1f);
        return paced with
        {
            Kind = kind,
            Centre = kind == MotionKind.Orbit ? paced.Centre == Vector3.Zero ? UsualReach : paced.Centre : default,
            Height = kind == MotionKind.Bob ? paced.Height == 0f ? 0.5f : paced.Height : 0f,
            Points = kind == MotionKind.Path ? paced.Points is { Count: > 0 } ? paced.Points : [UsualReach] : null,
        };
    }

    private static Vector3? PositionOf(Scene scene, Guid id) =>
        scene.Furnishings.Find(item => item.Id == id)?.Placement.Position
        ?? scene.Lights.Find(item => item.Id == id)?.Position
        ?? scene.Effects.Find(item => item.Id == id)?.Position;
}
