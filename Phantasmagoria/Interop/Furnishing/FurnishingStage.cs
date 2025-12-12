using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine.Group;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Staging;
using LayoutTransform = FFXIVClientStructs.FFXIV.Client.LayoutEngine.Transform;

namespace Phantasmagoria.Interop.Furnishing;

internal sealed unsafe class FurnishingStage(
    SharedGroupFunctions functions,
    FurnishingCatalogue catalogue,
    CapabilityRegistry capabilities,
    TransitionLog transitions,
    IPluginLog log) : ISceneStage
{
    private sealed record Placed(nint Address, SceneFurnishing Item);

    private readonly Dictionary<Guid, Placed> placed = [];
    private readonly HashSet<Guid> refused = [];
    private IReadOnlyList<SceneFurnishing>? realised;
    private bool visible = true;

    public int LiveCount => placed.Count;

    public int LoadedCount { get; private set; }

    public int TotalSpawned { get; private set; }

    public int TotalDestroyed { get; private set; }

    public int FailedSpawns { get; private set; }

    public int KeptOutByTheAllowlist { get; private set; }

    public void Reconcile(IReadOnlyList<SceneFurnishing> wanted)
    {
        if (ReferenceEquals(wanted, realised) || !capabilities.IsUsable(CapabilityId.Furnishing))
        {
            return;
        }

        realised = wanted;
        var wantedById = wanted.ToDictionary(item => item.Id);

        foreach (var (id, existing) in placed.ToArray())
        {
            if (!wantedById.TryGetValue(id, out var item) || item.Model != existing.Item.Model)
            {
                Destroy(id, existing);
            }
            else if (item.Placement != existing.Item.Placement)
            {
                Move(existing, item);
            }
        }

        foreach (var item in wanted)
        {
            if (!placed.ContainsKey(item.Id) && !refused.Contains(item.Id))
            {
                Create(item);
            }
        }
    }

    public void Tend(TimeSpan elapsed)
    {
        var loaded = 0;
        foreach (var furnishing in placed.Values)
        {
            var instance = (SharedGroupLayoutInstance*)furnishing.Address;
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
        foreach (var furnishing in placed.Values)
        {
            ((SharedGroupLayoutInstance*)furnishing.Address)->SetActive(shouldBeVisible);
        }
    }

    public void DestroyAll(string cause)
    {
        transitions.Record($"furnishings — {cause}", LiveCount);
        realised = null;
        refused.Clear();
        if (placed.Count == 0)
        {
            return;
        }

        log.Information("Destroying {Count} furnishings: {Cause}", placed.Count, cause);
        foreach (var (id, existing) in placed.ToArray())
        {
            Destroy(id, existing);
        }

        LoadedCount = 0;
        visible = true;
    }

    private void Create(SceneFurnishing item)
    {
        if (!catalogue.Allows(item.Model))
        {
            refused.Add(item.Id);
            KeptOutByTheAllowlist++;
            return;
        }

        var instance = functions.Create(item.Model.SharedGroupPath, ToLayoutTransform(item.Placement));
        if (instance == null)
        {
            refused.Add(item.Id);
            FailedSpawns++;
            return;
        }

        if (!visible)
        {
            instance->SetActive(false);
        }

        placed[item.Id] = new Placed((nint)instance, item);
        TotalSpawned++;
    }

    private void Move(Placed existing, SceneFurnishing item)
    {
        var instance = (SharedGroupLayoutInstance*)existing.Address;
        var transform = ToLayoutTransform(item.Placement);
        instance->SetTransformImpl(&transform);
        instance->Instances.ApplyTransforms();
        placed[item.Id] = existing with { Item = item };
    }

    private void Destroy(Guid id, Placed existing)
    {
        functions.Destroy((SharedGroupLayoutInstance*)existing.Address);
        placed.Remove(id);
        TotalDestroyed++;
    }

    private static LayoutTransform ToLayoutTransform(Placement placement) => new()
    {
        Translation = placement.Position,
        Rotation = placement.Rotation,
        Scale = placement.Scale,
    };
}
