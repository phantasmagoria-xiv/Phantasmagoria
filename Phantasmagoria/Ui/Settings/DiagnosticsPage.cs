using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Interop.Effects;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Lighting;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Safety;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Settings;

// The numbers behind the stage, for finding out why something is not showing.
internal sealed class DiagnosticsPage(
    LiveStateController liveState,
    SceneRealiser realiser,
    IObjectTable objects,
    FurnishingCatalogue catalogue,
    FurnishingStage furnishings,
    LightStage lights,
    EffectStage effects,
    TransitionLog transitions) : ISettingsPage
{
    public string Title => "Diagnostics";

    public void Draw()
    {
        Kit.Heading("Where you are");
        var location = liveState.Location;
        using (var grid = new PropertyGrid("location"))
        {
            if (grid.Shown)
            {
                Fact("Kind", location.Kind.ToString());
                Fact("World, territory", $"{location.WorldId}, {location.TerritoryType}");
                Fact("Ward", Numbered(location.Ward));
                Fact("Plot", Numbered(location.Plot));
                Fact("Room", Numbered(location.Room));
                Fact("Division", location.Division.ToString());
                Fact("Scene key", realiser.Stage?.Key ?? "none");
                Fact("Zone changes seen", liveState.ZoneChangesSeen.ToString());
            }
        }

        ImGui.Spacing();
        Kit.Heading("Yard anchor");
        if (liveState.YardAnchor is { } anchor)
        {
            using var grid = new PropertyGrid("anchor");
            if (grid.Shown)
            {
                Fact("Anchored to", $"ward {Numbered(anchor.Yard.Ward)}, plot {Numbered(anchor.Yard.Plot)}");
                Fact("Land", anchor.Land is { } land ? $"{land.Half.X * 2f:0.#} by {land.Half.Y * 2f:0.#}" : "not known");
                if (anchor.Land is { } known && objects.LocalPlayer is { } player)
                {
                    Fact("Beyond its edge", $"{known.BeyondTheEdge(player.Position):0.0}");
                }

                Fact("Yard weight", $"{liveState.YardWeight:P0}");
                Fact("Applied weight", $"{liveState.Weight * liveState.YardWeight:P0}");
            }
        }
        else
        {
            Kit.Muted("No anchor. On a yard, the environment covers the whole ward.");
        }

        ImGui.Spacing();
        Kit.Heading("What's shown");
        DrawStages();
        Kit.MutedWrapped($"Furnishings loaded {furnishings.LoadedCount}, blocked by the allowlist {furnishings.KeptOutByTheAllowlist}. Effect loop refreshes {effects.LoopRefreshes}. Catalogue: {catalogue.AllowedCount} furnishings allowed, {catalogue.KeptOut.Count} left out because players can't get them in the game.");

        ImGui.Spacing();
        Kit.Heading("Removal log");
        Kit.MutedWrapped("Newest last. Alive is how many objects were still in the world when that event ran.");
        DrawTeardownLog();
    }

    private void DrawStages()
    {
        // What is shown, so the kinds a guest has not allowed are not counted for them.
        var scene = realiser.Shown;
        using var table = ImRaii.Table("stages", 6, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.NoSavedSettings);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupColumn("Kind", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("In scene");
        ImGui.TableSetupColumn("Live");
        ImGui.TableSetupColumn("Spawned");
        ImGui.TableSetupColumn("Destroyed");
        ImGui.TableSetupColumn("Failed");
        ImGui.TableHeadersRow();
        StageRow("Furnishings", scene.Furnishings.Count, furnishings.LiveCount, furnishings.TotalSpawned, furnishings.TotalDestroyed, furnishings.FailedSpawns.ToString());
        StageRow("Lights", scene.Lights.Count, lights.LiveCount, lights.TotalSpawned, lights.TotalDestroyed, lights.FailedSpawns.ToString());
        StageRow("Effects", scene.Effects.Count, effects.LiveCount, effects.TotalSpawned, effects.TotalDestroyed, "—");
    }

    private void DrawTeardownLog()
    {
        using var table = ImRaii.Table("teardown", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.NoSavedSettings);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupColumn("When", ImGuiTableColumnFlags.WidthFixed, Kit.Scaled(96f));
        ImGui.TableSetupColumn("Alive", ImGuiTableColumnFlags.WidthFixed, Kit.Scaled(48f));
        ImGui.TableSetupColumn("What", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableHeadersRow();
        foreach (var entry in transitions.Entries)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{entry.At.ToLocalTime():HH:mm:ss.fff}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(entry.LiveObjects.ToString());
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(entry.What);
        }
    }

    private static void StageRow(string kind, int inScene, int live, int spawned, int destroyed, string failed)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(kind);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(inScene.ToString());
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(live.ToString());
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(spawned.ToString());
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(destroyed.ToString());
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(failed);
    }

    private static void Fact(string name, string value)
    {
        PropertyGrid.Row(name);
        ImGui.TextUnformatted(value);
    }

    private static string Numbered(int zeroBased) => zeroBased < 0 ? "—" : $"{zeroBased + 1} (raw {zeroBased})";
}
