using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Staging;

namespace Phantasmagoria.Interop.Lighting;

internal sealed unsafe class LightStage(
    LightFunctions functions,
    CapabilityRegistry capabilities,
    TransitionLog transitions,
    IPluginLog log) : ISceneStage
{
    private sealed record Placed(nint Address, SceneLight Item, int Seed);

    private readonly Dictionary<Guid, Placed> placed = [];
    private readonly HashSet<Guid> refused = [];
    private IReadOnlyList<SceneLight>? realised;
    private LightAnimation animation = LightAnimation.Steady;
    private TimeSpan clock;
    private bool visible = true;

    public int LiveCount => placed.Count;

    public int TotalSpawned { get; private set; }

    public int TotalDestroyed { get; private set; }

    public int FailedSpawns { get; private set; }

    public void Reconcile(IReadOnlyList<SceneLight> wanted, LightAnimation wantedAnimation)
    {
        animation = wantedAnimation;
        if (ReferenceEquals(wanted, realised) || !capabilities.IsUsable(CapabilityId.Light))
        {
            return;
        }

        realised = wanted;
        var wantedById = wanted.ToDictionary(item => item.Id);

        foreach (var (id, existing) in placed.ToArray())
        {
            if (!wantedById.TryGetValue(id, out var item) || MustBeRebuilt(existing.Item, item))
            {
                Destroy(id, existing);
            }
            else
            {
                placed[id] = existing with { Item = item };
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
        clock += elapsed;
        if (!visible)
        {
            return;
        }

        foreach (var light in placed.Values)
        {
            var current = LightAnimator.Evaluate(light.Item.Look, animation, clock.TotalSeconds, light.Seed);
            LightFunctions.Apply((GameLight*)light.Address, current);
        }
    }

    public void SetVisible(bool shouldBeVisible)
    {
        if (visible == shouldBeVisible)
        {
            return;
        }

        visible = shouldBeVisible;
        foreach (var light in placed.Values)
        {
            LightFunctions.SetVisible((GameLight*)light.Address, shouldBeVisible);
        }
    }

    public void DestroyAll(string cause)
    {
        transitions.Record($"lights — {cause}", LiveCount);
        realised = null;
        refused.Clear();
        if (placed.Count == 0)
        {
            return;
        }

        log.Information("Destroying {Count} lights: {Cause}", placed.Count, cause);
        foreach (var (id, existing) in placed.ToArray())
        {
            Destroy(id, existing);
        }

        visible = true;
    }

    private static bool MustBeRebuilt(SceneLight existing, SceneLight wanted) =>
        existing.Shape != wanted.Shape || existing.Position != wanted.Position;

    private void Create(SceneLight item)
    {
        var light = functions.Create(item.Shape, item.Position, item.Look);
        if (light == null)
        {
            refused.Add(item.Id);
            FailedSpawns++;
            return;
        }

        if (!visible)
        {
            LightFunctions.SetVisible(light, false);
        }

        placed[item.Id] = new Placed((nint)light, item, Seed: TotalSpawned);
        TotalSpawned++;
        capabilities.ConfirmSelfTest(CapabilityId.Light);
    }

    private void Destroy(Guid id, Placed existing)
    {
        LightFunctions.Destroy((GameLight*)existing.Address);
        placed.Remove(id);
        TotalDestroyed++;
    }
}
