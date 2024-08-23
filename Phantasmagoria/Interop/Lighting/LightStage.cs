using System.Numerics;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Interop.Staging;

namespace Phantasmagoria.Interop.Lighting;

internal sealed unsafe class LightStage(
    LightFunctions functions,
    CapabilityRegistry capabilities,
    TransitionLog transitions,
    IPluginLog log) : ISceneStage
{
    private sealed record PlacedLight(nint Address, LightLook Rest, int Seed);

    private readonly List<PlacedLight> lights = [];
    private TimeSpan clock;
    private bool visible = true;

    public int LiveCount => lights.Count;

    public int TotalSpawned { get; private set; }

    public int TotalDestroyed { get; private set; }

    public int FailedSpawns { get; private set; }

    public LightAnimation Animation { get; set; } = LightAnimation.Steady;

    public void Spawn(LightShape shape, LightLook look, IEnumerable<Vector3> positions)
    {
        if (!capabilities.IsUsable(CapabilityId.Light))
        {
            return;
        }

        foreach (var position in positions)
        {
            var light = functions.Create(shape, position, look);
            if (light == null)
            {
                FailedSpawns++;
                continue;
            }

            lights.Add(new PlacedLight((nint)light, look, Seed: TotalSpawned));
            TotalSpawned++;
        }

        if (lights.Count > 0)
        {
            capabilities.ConfirmSelfTest(CapabilityId.Light);
        }

        log.Information("{Live} lights now live", LiveCount);
    }

    public LightLook RestLookOf(int index) => lights[index].Rest;

    public void Restyle(LightLook look)
    {
        for (var index = 0; index < lights.Count; index++)
        {
            Restyle(index, look);
        }
    }

    public void Restyle(int index, LightLook look) => lights[index] = lights[index] with { Rest = look };

    public void Tend(TimeSpan elapsed)
    {
        clock += elapsed;
        if (!visible)
        {
            return;
        }

        foreach (var light in lights)
        {
            var current = LightAnimator.Evaluate(light.Rest, Animation, clock.TotalSeconds, light.Seed);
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
        foreach (var light in lights)
        {
            LightFunctions.SetVisible((GameLight*)light.Address, shouldBeVisible);
        }
    }

    public void DestroyAll(string cause)
    {
        transitions.Record($"lights — {cause}", LiveCount);
        foreach (var light in lights)
        {
            LightFunctions.Destroy((GameLight*)light.Address);
            TotalDestroyed++;
        }

        lights.Clear();
        visible = true;
    }
}
