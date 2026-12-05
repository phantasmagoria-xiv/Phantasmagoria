using System.Numerics;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Staging;
using GameLight = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Light;

namespace Phantasmagoria.Interop.Lighting;

// Every look a light is given comes from the desk, whose last word is the flash limiter.
internal sealed unsafe class LightStage(
    LightFunctions functions,
    GoboProjector gobos,
    CapabilityRegistry capabilities,
    TransitionLog transitions,
    IPluginLog log) : ISceneStage
{
    private sealed record Placed(nint Address, LightShape Shape, Vector3 Position, Quaternion Aim, LightPattern? Pattern = null, LightShadows Shadows = LightShadows.None);

    private readonly Dictionary<Guid, Placed> placed = [];
    private readonly Dictionary<Guid, LightShape> shapes = [];

    private readonly Dictionary<Guid, LightPattern> patterns = [];
    private readonly Dictionary<Guid, LightShadows> shadows = [];
    private readonly Dictionary<Guid, Guid> zoned = [];
    private Func<Guid, float>? zonedPresence;
    private readonly HashSet<Guid> refused = [];
    private readonly HashSet<Guid> shown = [];
    private IReadOnlyList<SceneLight> realised = [];
    private bool visible = true;

    public LightDesk Desk { get; } = new();

    public ShowTime Show { get; set; } = new();

    public SubStages SubStages { get; set; } = new();

    public Func<bool> FlashingGranted { get; set; } = () => false;

    public Func<FlashLimit> FlashLimitChosen { get; set; } = () => default;

    public int LiveCount => placed.Count;

    public nint AddressOf(Guid id) => placed.TryGetValue(id, out var light) ? light.Address : 0;

    public int CastingShadows => placed.Values.Count(light => light.Shadows != LightShadows.None);

    public float Presence { get; set; } = 1f;

    public int TotalSpawned { get; private set; }

    public int TotalDestroyed { get; private set; }

    public int FailedSpawns { get; private set; }

    public void Reconcile(IReadOnlyList<SceneLight> wanted)
    {
        if (ReferenceEquals(wanted, realised) || !capabilities.IsUsable(CapabilityId.Light))
        {
            return;
        }

        realised = wanted;
        shapes.Clear();
        patterns.Clear();
        shadows.Clear();
        zoned.Clear();
        var casting = 0;
        foreach (var light in wanted)
        {
            shapes[light.Id] = light.Shape;
            if (light.Zone is { } zone)
            {
                zoned[light.Id] = zone;
            }

            // The budget holds however the scene arrived.
            shadows[light.Id] = light.Shadows != LightShadows.None && ++casting > SceneBudget.ShadowedLights ? LightShadows.None : light.Shadows;
            if (light.Pattern is not null || light.ProjectedPicture is not null)
            {
                patterns[light.Id] = new LightPattern(light.Pattern, light.ProjectedPicture);
            }
        }
    }

    // A light taken out of the scene stays until the desk has faded it out, so the frames say which lights exist.
    public void Tend(TimeSpan elapsed)
    {
        if (!visible)
        {
            return;
        }

        Unpicture(gobos.Forgotten());
        zonedPresence ??= id => zoned.TryGetValue(id, out var zone) ? SubStages.PresenceOf(zone) : 1f;
        var frames = Desk.Frame(realised, Show.Tempo, Show.Seconds, Presence, elapsed, FlashingGranted(), FlashLimitChosen(), zoned.Count == 0 ? null : zonedPresence);
        shown.Clear();
        foreach (var frame in frames)
        {
            if (shown.Add(frame.Id))
            {
                Realise(frame);
            }
        }

        foreach (var (id, existing) in placed.ToArray())
        {
            if (!shown.Contains(id))
            {
                Destroy(id, existing);
            }
        }
    }

    public void SetVisible(bool shouldBeVisible)
    {
        if (visible == shouldBeVisible)
        {
            return;
        }

        visible = shouldBeVisible;
        if (!shouldBeVisible)
        {
            Desk.Blackout();
        }

        foreach (var light in placed.Values)
        {
            LightFunctions.SetVisible((GameLight*)light.Address, shouldBeVisible);
        }
    }

    public void DestroyAll(string cause)
    {
        transitions.Record($"lights — {cause}", LiveCount);
        realised = [];
        shapes.Clear();
        patterns.Clear();
        shadows.Clear();
        zoned.Clear();
        refused.Clear();
        Desk.Blackout();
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

    private void Realise(LightFrame frame)
    {
        var shape = shapes.TryGetValue(frame.Id, out var wanted) ? wanted : (LightShape?)null;
        if (placed.TryGetValue(frame.Id, out var existing) && shape is { } now && now != existing.Shape)
        {
            Destroy(frame.Id, existing);
            existing = null;
        }

        if (existing is null)
        {
            if (shape is null || refused.Contains(frame.Id))
            {
                return;
            }

            Create(frame, shape.Value);
            return;
        }

        var light = (GameLight*)existing.Address;
        if (frame.Position != existing.Position || frame.Aim != existing.Aim)
        {
            LightFunctions.Move(light, frame.Position, frame.Aim);
            placed[frame.Id] = existing with { Position = frame.Position, Aim = frame.Aim };
        }

        LightFunctions.Apply(light, frame.Look);
        Pattern(frame.Id, placed[frame.Id]);
        Shadow(frame.Id, placed[frame.Id]);
    }

    // A light the desk is still fading out of the scene keeps the shadows it had.
    private void Shadow(Guid id, Placed existing)
    {
        if (shadows.TryGetValue(id, out var wanted) && wanted != existing.Shadows)
        {
            LightFunctions.Shadow((GameLight*)existing.Address, wanted);
            placed[id] = existing with { Shadows = wanted };
        }
    }

    private void Pattern(Guid id, Placed existing)
    {
        var wanted = patterns.GetValueOrDefault(id);
        if (wanted?.Picture is { } picture && gobos.SheetOf(picture) is { } sheet)
        {
            wanted = wanted with { Frame = sheet.FrameAt(Show.Seconds, FlashingGranted(), FlashLimitChosen()) };
        }

        if (wanted != existing.Pattern)
        {
            placed[id] = existing with { Pattern = gobos.Project((GameLight*)existing.Address, wanted, existing.Pattern) };
        }
    }

    private void Unpicture(IReadOnlyList<string> gone)
    {
        if (gone.Count == 0)
        {
            return;
        }

        foreach (var (id, existing) in placed.ToArray())
        {
            if (existing.Pattern?.Picture is { } picture && gone.Contains(picture))
            {
                placed[id] = existing with { Pattern = gobos.Project((GameLight*)existing.Address, patterns.GetValueOrDefault(id), existing.Pattern) };
            }
        }

        gobos.Release();
    }

    private void Create(LightFrame frame, LightShape shape)
    {
        var light = functions.Create(shape, frame.Position, frame.Aim, frame.Look);
        if (light == null)
        {
            refused.Add(frame.Id);
            FailedSpawns++;
            return;
        }

        placed[frame.Id] = new Placed((nint)light, shape, frame.Position, frame.Aim);
        Pattern(frame.Id, placed[frame.Id]);
        Shadow(frame.Id, placed[frame.Id]);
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
