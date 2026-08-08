using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Diagnostics;
using Phantasmagoria.Interop.Effects;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Lighting;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Safety;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Settings;

// The numbers behind the stage, for finding out why something is not showing.
internal sealed class DiagnosticsPage(
    CapabilityRegistry capabilities,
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
        Kit.Heading("What works in this game version");
        DrawWhatWorks();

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
            Kit.Muted("Not on a yard stage.");
        }

        ImGui.Spacing();
        Kit.Heading("What's shown");
        DrawStages();
        Kit.MutedWrapped($"Furnishings loaded {furnishings.LoadedCount}, blocked by the allowlist {furnishings.KeptOutByTheAllowlist}. Effect loop refreshes {effects.LoopRefreshes}. Catalogue: {catalogue.AllowedCount} furnishings allowed, {catalogue.KeptOut.Count} left out because players can't get them in the game.");

        ImGui.Spacing();
        Kit.Heading("Frame time");
        DrawTimings(FrameClock.Timings);

        ImGui.Spacing();
        Kit.Heading("Removal log");
        Kit.MutedWrapped("Newest last. Alive is how many objects were still in the world when that event ran.");
        DrawTeardownLog();
    }

    private void DrawWhatWorks()
    {
        using var table = ImRaii.Table("capabilities", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.NoSavedSettings);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupColumn("Feature", ImGuiTableColumnFlags.WidthStretch, 2f);
        ImGui.TableSetupColumn("State", ImGuiTableColumnFlags.WidthStretch, 1.4f);
        ImGui.TableSetupColumn("Detail", ImGuiTableColumnFlags.WidthStretch, 2f);
        ImGui.TableHeadersRow();
        foreach (var status in capabilities.All)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(PlainWords.Of(status.Id));
            ImGui.TableNextColumn();
            ImGui.TextColored(ColourOf(status.State), PlainWords.Of(status.State));
            ImGui.TableNextColumn();
            ImGui.TextWrapped(status.Detail ?? string.Empty);
        }

        var hasPenumbra = HasPenumbra();
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextUnformatted("Penumbra (optional)");
        ImGui.TableNextColumn();
        ImGui.TextColored(hasPenumbra ? Palette.Good : Palette.Caution, hasPenumbra ? "Available" : "Not found");
        ImGui.TableNextColumn();
        ImGui.TextWrapped(hasPenumbra ? "Shows posters, text signs, a group's own models and pictures on furnishings." : "Install or turn on Penumbra to see posters, text signs, a group's own models and pictures on furnishings. Everything else works without it.");
    }

    public Func<bool> HasPenumbra { get; set; } = () => true;

    private static System.Numerics.Vector4 ColourOf(CapabilityState state) => state switch
    {
        CapabilityState.Available => Palette.Good,
        CapabilityState.AwaitingSelfTest => Palette.Caution,
        CapabilityState.Unresolved => Palette.Muted,
        _ => Palette.Bad,
    };

    private static void DrawTimings(FrameTimings timings)
    {
        Kit.MutedWrapped($"The service's own work takes {timings.AverageFrame:0.00} ms a frame on average ({timings.LastFrame:0.00} ms in the last). "
            + $"At 60 frames a second a frame lasts 16.7 ms. A frame where it took {FrameTimings.SpikeMilliseconds:0} ms or more is listed below as a hitch.");
        if (Kit.Button("Start over", "Clears the figures and the hitches below."))
        {
            timings.Clear();
        }

        using (var table = ImRaii.Table("parts", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.NoSavedSettings))
        {
            if (table)
            {
                ImGui.TableSetupColumn("Part", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("Now (ms)");
                ImGui.TableSetupColumn("Usually");
                ImGui.TableSetupColumn("Worst");
                ImGui.TableHeadersRow();
                foreach (var part in timings.Parts.OrderByDescending(part => part.Average))
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(part.Name);
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted($"{part.Last:0.00}");
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted($"{part.Average:0.00}");
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted($"{part.Worst:0.0}");
                }
            }
        }

        ImGui.Spacing();
        Kit.Heading("Hitches");
        if (timings.Spikes.Count == 0)
        {
            Kit.Muted("None yet.");
            return;
        }

        foreach (var spike in timings.Spikes)
        {
            var worst = string.Join(", ", spike.Worst.Select(part => $"{part.Name} {part.Milliseconds:0.0}"));
            ImGui.TextWrapped($"{spike.At.ToLocalTime():HH:mm:ss}  {spike.Milliseconds:0.0} ms in {spike.Where}: {worst}");
        }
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
