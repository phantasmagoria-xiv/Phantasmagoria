// Call sequence ported from VFXEditor (MIT, https://github.com/0ceal0t/Dalamud-VFXEditor).

using System.Numerics;
using System.Text;
using Dalamud.Game;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Interop.Staging;

namespace Phantasmagoria.Interop.Effects;

internal sealed unsafe class EffectStage : ISceneStage
{
    private const byte NeedsUpdateFlag = 0x02;
    private const uint PlayWholeEffect = 0xFFFFFFFF;
    private static readonly byte[] EffectPool = Encoding.UTF8.GetBytes("Client.System.Scheduler.Instance.VfxObject\0");
    private static readonly TimeSpan LoopRefreshInterval = TimeSpan.FromSeconds(15);

    private sealed record PlacedEffect(string Path, Vector3 Position)
    {
        public nint Address { get; set; }
    }

    private readonly CapabilityRegistry capabilities;
    private readonly TransitionLog transitions;
    private readonly IDataManager data;
    private readonly IPluginLog log;
    private readonly delegate* unmanaged<byte*, byte*, GameEffect*> create;
    private readonly delegate* unmanaged<GameEffect*, float, uint, nint> play;
    private static delegate* unmanaged<GameEffect*, nint> remove;
    private readonly List<PlacedEffect> effects = [];
    private TimeSpan sinceRefresh;
    private bool visible = true;

    public EffectStage(ISigScanner scanner, CapabilityRegistry capabilities, TransitionLog transitions, IDataManager data, IPluginLog log)
    {
        this.capabilities = capabilities;
        this.transitions = transitions;
        this.data = data;
        this.log = log;

        var resolved =
            scanner.TryScanText(Signatures.StaticEffectCreate, out var createAddress)
            & scanner.TryScanText(Signatures.StaticEffectPlay, out var playAddress)
            & scanner.TryScanText(Signatures.StaticEffectRemove, out var removeAddress);
        if (!resolved)
        {
            capabilities.Report(CapabilityId.Effect, CapabilityState.SignatureMissing);
            return;
        }

        create = (delegate* unmanaged<byte*, byte*, GameEffect*>)createAddress;
        play = (delegate* unmanaged<GameEffect*, float, uint, nint>)playAddress;
        remove = (delegate* unmanaged<GameEffect*, nint>)removeAddress;
        capabilities.Report(CapabilityId.Effect, CapabilityState.AwaitingSelfTest);
    }

    public int LiveCount => effects.Count;

    public int TotalSpawned { get; private set; }

    public int TotalDestroyed { get; private set; }

    public int LoopRefreshes { get; private set; }

    public bool Exists(string path) => path.EndsWith(".avfx", StringComparison.OrdinalIgnoreCase) && data.FileExists(path);

    public void Spawn(string path, IEnumerable<Vector3> positions)
    {
        if (!capabilities.IsUsable(CapabilityId.Effect) || !Exists(path))
        {
            return;
        }

        foreach (var position in positions)
        {
            var effect = new PlacedEffect(path, position);
            if (Start(effect))
            {
                effects.Add(effect);
                TotalSpawned++;
            }
        }

        if (effects.Count > 0)
        {
            capabilities.ConfirmSelfTest(CapabilityId.Effect);
        }

        log.Information("{Live} effects now live", LiveCount);
    }

    public void Tend(TimeSpan elapsed)
    {
        sinceRefresh += elapsed;
        if (!visible || sinceRefresh < LoopRefreshInterval)
        {
            return;
        }

        sinceRefresh = TimeSpan.Zero;
        foreach (var effect in effects)
        {
            Stop(effect);
            Start(effect);
        }

        LoopRefreshes++;
    }

    public void SetVisible(bool shouldBeVisible)
    {
        if (visible == shouldBeVisible)
        {
            return;
        }

        visible = shouldBeVisible;
        foreach (var effect in effects)
        {
            if (shouldBeVisible)
            {
                Start(effect);
            }
            else
            {
                Stop(effect);
            }
        }
    }

    public void DestroyAll(string cause)
    {
        transitions.Record($"effects — {cause}", LiveCount);
        foreach (var effect in effects)
        {
            Stop(effect);
            TotalDestroyed++;
        }

        effects.Clear();
        visible = true;
    }

    private bool Start(PlacedEffect effect)
    {
        GameEffect* instance;
        fixed (byte* path = Encoding.UTF8.GetBytes(effect.Path + '\0'))
        fixed (byte* pool = EffectPool)
        {
            instance = create(path, pool);
        }

        if (instance == null)
        {
            return false;
        }

        play(instance, 0f, PlayWholeEffect);
        instance->Position = effect.Position;
        instance->Rotation = Quaternion.Identity;
        instance->Scale = Vector3.One;
        instance->Flags |= NeedsUpdateFlag;

        effect.Address = (nint)instance;
        return true;
    }

    private static void Stop(PlacedEffect effect)
    {
        if (effect.Address == 0)
        {
            return;
        }

        remove((GameEffect*)effect.Address);
        effect.Address = 0;
    }
}
