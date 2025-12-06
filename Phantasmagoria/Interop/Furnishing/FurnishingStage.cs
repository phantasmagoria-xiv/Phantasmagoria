using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine.Group;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Interop.Staging;
using LayoutTransform = FFXIVClientStructs.FFXIV.Client.LayoutEngine.Transform;

namespace Phantasmagoria.Interop.Furnishing;

internal sealed unsafe class FurnishingStage(
    SharedGroupFunctions functions,
    CapabilityRegistry capabilities,
    TransitionLog transitions,
    IPluginLog log) : ISceneStage
{
    private readonly List<nint> instances = [];
    private bool visible = true;

    public int LiveCount => instances.Count;

    public int LoadedCount { get; private set; }

    public int TotalSpawned { get; private set; }

    public int TotalDestroyed { get; private set; }

    public int FailedSpawns { get; private set; }

    public void Spawn(FurnishingModel model, IEnumerable<Placement> placements)
    {
        if (!capabilities.IsUsable(CapabilityId.Furnishing))
        {
            return;
        }

        foreach (var placement in placements)
        {
            var instance = functions.Create(model.SharedGroupPath, ToLayoutTransform(placement));
            if (instance == null)
            {
                FailedSpawns++;
                continue;
            }

            instances.Add((nint)instance);
            TotalSpawned++;
        }

        log.Information("Spawned {Model}; {Live} furnishings now live", model.SharedGroupPath, LiveCount);
    }

    public void Tend(TimeSpan elapsed)
    {
        var loaded = 0;
        foreach (SharedGroupLayoutInstance* instance in instances)
        {
            if (!SharedGroupFunctions.IsLoaded(instance))
            {
                continue;
            }

            loaded++;
            instance->Instances.SetCollidersActive(false);
        }

        LoadedCount = loaded;
        if (loaded > 0)
        {
            capabilities.ConfirmSelfTest(CapabilityId.Furnishing);
        }
    }

    public void SetVisible(bool shouldBeVisible)
    {
        if (visible == shouldBeVisible)
        {
            return;
        }

        visible = shouldBeVisible;
        foreach (SharedGroupLayoutInstance* instance in instances)
        {
            instance->SetActive(shouldBeVisible);
        }
    }

    public void DestroyAll(string cause)
    {
        transitions.Record($"furnishings — {cause}", LiveCount);
        if (instances.Count == 0)
        {
            return;
        }

        foreach (SharedGroupLayoutInstance* instance in instances)
        {
            functions.Destroy(instance);
            TotalDestroyed++;
        }

        log.Information("Destroyed {Count} furnishings: {Cause}", instances.Count, cause);
        instances.Clear();
        LoadedCount = 0;
        visible = true;
    }

    private static LayoutTransform ToLayoutTransform(Placement placement) => new()
    {
        Translation = placement.Position,
        Rotation = placement.Rotation,
        Scale = placement.Scale,
    };
}
