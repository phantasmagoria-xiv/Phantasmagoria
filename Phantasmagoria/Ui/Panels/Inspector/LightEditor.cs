using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// The chosen lights: a change to one setting is made on them all, and the rest of what sets them apart is kept.
internal sealed class LightEditor(Workbench bench, GoboPicker gobos)
{
    private (Scene? Scene, int Changes) chosenFor;
    private HashSet<Guid> chosen = [];
    private SceneLight? first;

    public void Draw()
    {
        if (First() is not { } light)
        {
            return;
        }

        using var grid = new PropertyGrid("light");
        if (!grid.Shown)
        {
            return;
        }

        var ids = chosen;
        var shape = LightControls.Shape(light.Shape);
        if (shape != light.Shape)
        {
            bench.Apply(scene => scene.Relit(ids, each => each with { Shape = shape }));
        }

        Relook(light, LightControls.Look(light.Look));
        Reanimate(light, LightControls.Animation(light.Animation));
        if (GoboCatalogue.Takes(light.Shape))
        {
            PropertyGrid.Row("Pattern", "Cast on floors and walls. Spot and flat lights only.");
            if (gobos.Draw(light.Gobo, light.Picture) is { } pattern)
            {
                bench.Apply(scene => scene.Relit(ids, each => GoboCatalogue.Takes(each.Shape) ? each with { Gobo = pattern.Gobo, Picture = pattern.Picture } : each));
            }
        }

        if (bench.Scene.ShadowsOf(ids) is var (shadows, mixedShadows))
        {
            var room = SceneBudget.Admits(bench.Scene.Relit(ids, each => each.Shadows == LightShadows.None ? each with { Shadows = LightShadows.People } : each));
            if (LightControls.Shadows(shadows, mixedShadows, room) is { } picked)
            {
                bench.Apply(scene => scene.Relit(ids, each => each with { Shadows = picked }));
            }
        }
    }

    // For the card of the selection: colour and intensity, how it is animated, and how fast.
    public void DrawShort(bool brief)
    {
        if (First() is not { } light)
        {
            return;
        }

        using var grid = new PropertyGrid("light");
        if (grid.Shown)
        {
            Relook(light, LightControls.Brightness(light.Look));
            Reanimate(light, LightControls.Animation(light.Animation, withSpeed: !brief, withDepth: false));
        }
    }

    private void Relook(SceneLight light, LightLook look)
    {
        if (look != light.Look)
        {
            var ids = chosen;
            bench.Apply(scene => scene.Relit(ids, each => each with { Look = each.Look.Carrying(light.Look, look) }), gesture: $"light look {bench.Selection.Changes}");
        }
    }

    private void Reanimate(SceneLight light, LightAnimation animation)
    {
        if (animation != light.Animation)
        {
            var ids = chosen;
            bench.Apply(scene => scene.Relit(ids, each => each with { Animation = each.Animation.Carrying(light.Animation, animation) }), gesture: $"light animation {bench.Selection.Changes}");
        }
    }

    private SceneLight? First()
    {
        var selection = bench.Selection;
        if (!ReferenceEquals(chosenFor.Scene, bench.Scene) || chosenFor.Changes != selection.Changes)
        {
            chosenFor = (bench.Scene, selection.Changes);
            chosen = bench.Scene.Lights.Where(light => selection.All.Contains(light.Id)).Select(light => light.Id).ToHashSet();
            first = bench.Scene.Lights.Find(light => selection.All.Contains(light.Id));
        }

        return first;
    }
}
