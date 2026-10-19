using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Settings;

// Which of its two layouts the Studio wears: one choice for all of it, and each workspace may have its own.
internal sealed class StudioPage(StudioLayoutStore layouts, Func<bool> worldIsFaulted) : ISettingsPage
{
    private const string Preview = " (preview)";
    private const string SameAsAbove = "Same as above";

    public string Title => "Studio";

    public void Draw()
    {
        var layout = layouts.Layout;
        Kit.Heading("Studio layout");
        if (worldIsFaulted())
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, "World-first failed to draw. Using classic until the plugin reloads. Details in /xllog.", Palette.Caution);
        }

        ImGui.Spacing();
        using (var grid = new PropertyGrid("layout"))
        {
            if (grid.Shown)
            {
                PropertyGrid.Row("Studio layout", "For every workspace without its own below.");
                if (Chosen("##general", layout.Shell, withSameAsAbove: false, out var general) && general is { } shell)
                {
                    Change(kept => kept with { Shell = shell });
                }

                foreach (var arrangement in Workspaces.All)
                {
                    PropertyGrid.Row(arrangement.Name, $"Switching to {arrangement.Name} switches to this layout.");
                    if (Chosen($"##{arrangement.Name}", layout.OwnShellOf(arrangement.Workspace), withSameAsAbove: true, out var own))
                    {
                        Change(kept => kept.WithShellFor(arrangement.Workspace, own));
                    }
                }
            }
        }

        ImGui.Spacing();
        DrawWorld(layout);
        ImGui.Spacing();
        Kit.Heading("Swap layouts");
        Kit.MutedWrapped($"{Shortcuts.LabelOf(StudioCommand.SwapLayout)}, or type layout in the command box ({Shortcuts.LabelOf(StudioCommand.OpenCommandBox)}). From chat: /phantasm layout classic or world. Changes the workspace in view.");
    }

    // What only World-first uses, greyed while no workspace wears it.
    private void DrawWorld(StudioLayout layout)
    {
        var world = layout.InTheWorld;
        Kit.Heading("World-first");
        using var unused = ImRaii.Disabled(!Workspaces.All.Any(arrangement => layout.ShellIn(arrangement.Workspace) == Shell.World));
        var keepsClear = !world.OverTheHud;
        if (ImGui.Checkbox("Keep clear of the game's HUD", ref keepsClear))
        {
            Change(kept => kept.WithWorld(kept.InTheWorld with { OverTheHud = !keepsClear }));
        }

        Kit.Tip("Pieces step aside from hotbars, chat, minimap and the like. Dragged pieces stay put.");
        DrawPicking(world);
        DrawFading(world);
        var solid = world.Solid;
        if (ImGui.Checkbox("Solid panels", ref solid))
        {
            Change(kept => kept.WithWorld(kept.InTheWorld with { Solid = solid }));
        }

        Kit.Tip("Fully opaque, easier to read over a busy room.");
        var lessMotion = world.LessMotion;
        if (ImGui.Checkbox("Less motion", ref lessMotion))
        {
            Change(kept => kept.WithWorld(kept.InTheWorld with { LessMotion = lessMotion }));
        }

        Kit.Tip("No sliding or glowing. Dalamud's reduced motion turns this on.");
        Kit.MutedWrapped("Drag a piece by its edge to move it.");
        if (Kit.Button("Put everything back", null, world.HasMovedPieces ? null : "Nothing moved."))
        {
            Change(kept => kept.WithWorld(kept.InTheWorld.WithEverythingBack()));
        }
    }

    private void DrawFading(WorldShellLayout world)
    {
        if (Chosen("While the camera turns", world.Fade, NameOf) is { } fade)
        {
            Change(kept => kept.WithWorld(kept.InTheWorld with { Fade = fade }));
        }

        Kit.Tip("Fades the Studio while you turn the camera, not while walking.");
    }

    private static string NameOf(ShellFading fading) => fading switch
    {
        ShellFading.Stay => "Stays as it is",
        ShellFading.Away => "Fades away",
        _ => "Fades a little",
    };

    // True when another was chosen.
    private static T? Chosen<T>(string label, T current, Func<T, string> nameOf)
        where T : struct, Enum
    {
        T? chosen = null;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(Kit.Scaled(240f));
        using var combo = ImRaii.Combo($"##{label}", nameOf(current));
        if (combo)
        {
            foreach (var each in Enum.GetValues<T>())
            {
                if (ImGui.Selectable(nameOf(each), EqualityComparer<T>.Default.Equals(each, current)))
                {
                    chosen = each;
                }
            }
        }

        return chosen;
    }

    private void DrawPicking(WorldShellLayout world)
    {
        if (Chosen("A click in the world", world.Picking, NameOf) is { } reach)
        {
            Change(kept => kept.WithWorld(kept.InTheWorld with { Picking = reach }));
        }

        Kit.Tip("Alt+click reaches through walls and takes locked items. Click again for what's behind. The game gets the click too: pick markers only if that gets in the way.");
    }

    private static string NameOf(PickingReach reach) => reach switch
    {
        PickingReach.MarkersOnly => "Selects markers only",
        PickingReach.Nothing => "Does nothing",
        _ => "Selects markers and items",
    };

    private static string NameOf(Shell? shell) => shell switch
    {
        Shell.World => ShellNames.Of(Shell.World) + Preview,
        { } named => ShellNames.Of(named),
        null => SameAsAbove,
    };

    // True when a choice was made. A workspace may choose to have no layout of its own.
    private static bool Chosen(string id, Shell? current, bool withSameAsAbove, out Shell? chosen)
    {
        chosen = null;
        using var combo = ImRaii.Combo(id, NameOf(current));
        if (!combo)
        {
            return false;
        }

        var made = withSameAsAbove && ImGui.Selectable(SameAsAbove, current is null);
        foreach (var shell in Enum.GetValues<Shell>())
        {
            if (ImGui.Selectable(NameOf(shell), current == shell))
            {
                (chosen, made) = (shell, true);
            }
        }

        return made;
    }

    private void Change(Func<StudioLayout, StudioLayout> change)
    {
        layouts.Change(change);
        layouts.PersistChanges();
    }
}
