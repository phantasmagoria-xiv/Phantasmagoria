// Call sequence ported from Brio (GPL-3.0, https://github.com/Etheirys/Brio).

using System.Numerics;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Core.Effects;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Staging;

namespace Phantasmagoria.Interop.Effects;

internal sealed unsafe class EffectStage : ISceneStage
{
    private const byte HiddenUntilPlayedFlag = 0x08;
    private const uint PlayWholeEffect = 0xFFFFFFFF;

    private sealed record PlacedEffect(Guid Id, string Path)
    {
        public Vector3 Position { get; set; }

        public Motion? Motion { get; set; }

        public long Turn { get; set; }

        public nint Address { get; set; }
    }

    private readonly CapabilityRegistry capabilities;
    private readonly TransitionLog transitions;
    private readonly IDataManager data;
    private readonly IPluginLog log;
    private readonly CharacterEffectDetacher detacher;
    private readonly delegate* unmanaged<VfxObject*, float, uint, VfxObject*> play;
    private readonly List<PlacedEffect> effects = [];
    private readonly HashSet<Guid> refused = [];
    private IReadOnlyList<SceneEffect>? realised;
    private bool visible = true;

    public EffectStage(
        ISigScanner scanner,
        CapabilityRegistry capabilities,
        TransitionLog transitions,
        IDataManager data,
        CharacterEffectDetacher detacher,
        IPluginLog log)
    {
        this.capabilities = capabilities;
        this.transitions = transitions;
        this.data = data;
        this.log = log;
        this.detacher = detacher;

        if (!scanner.TryScanText(Signatures.StaticEffectPlay, out var address))
        {
            capabilities.Report(CapabilityId.Effect, CapabilityState.SignatureMissing);
            return;
        }

        play = (delegate* unmanaged<VfxObject*, float, uint, VfxObject*>)address;
        capabilities.Report(CapabilityId.Effect, CapabilityState.AwaitingSelfTest);
    }

    public ShowTime Show { get; set; } = new();

    // Off, every effect is played again every fifteen seconds. On, one whose own length is known is played again as it ends.
    public bool FollowsEffectLengths { get; set; }

    public int LiveCount => effects.Count;

    public int TotalSpawned { get; private set; }

    public int TotalDestroyed { get; private set; }

    public int LoopRefreshes { get; private set; }

    public bool Exists(string path) => path.EndsWith(".avfx", StringComparison.OrdinalIgnoreCase) && data.FileExists(path);

    public void Reconcile(IReadOnlyList<SceneEffect> wanted)
    {
        if (ReferenceEquals(wanted, realised) || !capabilities.IsUsable(CapabilityId.Effect))
        {
            return;
        }

        realised = wanted;
        var wantedById = wanted.ToDictionary(item => item.Id);

        foreach (var effect in effects.ToArray())
        {
            if (!wantedById.TryGetValue(effect.Id, out var item) || item.Path != effect.Path)
            {
                Stop(effect);
                effects.Remove(effect);
                TotalDestroyed++;
            }
            else
            {
                effect.Motion = item.Motion;
                if (item.Position != effect.Position)
                {
                    Move(effect, item.Position);
                }
            }
        }

        var alreadyPlaying = effects.Select(effect => effect.Id).ToHashSet();
        foreach (var item in wanted)
        {
            if (!alreadyPlaying.Contains(item.Id) && !refused.Contains(item.Id))
            {
                Begin(item);
            }
        }
    }

    public void Tend(TimeSpan elapsed)
    {
        if (!visible)
        {
            return;
        }

        var seconds = Show.Seconds;
        var refreshed = false;
        foreach (var effect in effects)
        {
            var turn = EffectLoop.TurnAt(seconds, PeriodOf(effect));
            if (turn != effect.Turn)
            {
                effect.Turn = turn;
                Stop(effect);
                Start(effect);
                refreshed = true;
            }
            else if (effect.Address != 0 && effect.Motion is { Moves: true })
            {
                var stands = Standing(effect);
                var instance = (VfxObject*)effect.Address;
                instance->Position = stands.Position;
                instance->Rotation = stands.Rotation;
            }
        }

        if (refreshed)
        {
            LoopRefreshes++;
        }
    }

    public TimeSpan PeriodOf(string path) =>
        FollowsEffectLengths ? EffectLoop.PeriodOf(detacher.EndFrameOf(path)) : EffectLoop.UsualPeriod;

    public int? TimelineEndFrameOf(string path) => detacher.EndFrameOf(path);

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
        refused.Clear();
        realised = null;
        detacher.ForgetAll();
        visible = true;
    }

    private void Begin(SceneEffect item)
    {
        var effect = new PlacedEffect(item.Id, item.Path) { Position = item.Position, Motion = item.Motion };
        effect.Turn = EffectLoop.TurnAt(Show.Seconds, PeriodOf(effect));
        if (!Exists(item.Path))
        {
            refused.Add(item.Id);
            return;
        }

        detacher.Track(item.Path);
        if (!visible)
        {
            effects.Add(effect);
            return;
        }

        if (!Start(effect))
        {
            refused.Add(item.Id);
            return;
        }

        effects.Add(effect);
        TotalSpawned++;
        capabilities.ConfirmSelfTest(CapabilityId.Effect);
    }

    private bool Start(PlacedEffect effect)
    {
        var instance = VfxObject.Create(effect.Path, string.Empty);
        if (instance == null)
        {
            return false;
        }

        instance->SomeFlags &= unchecked((byte)~HiddenUntilPlayedFlag);
        instance->Update(0f);
        var stands = Standing(effect);
        instance->Position = stands.Position;
        instance->Rotation = stands.Rotation;
        instance->Scale = Vector3.One;
        play(instance, 0f, PlayWholeEffect);

        effect.Address = (nint)instance;
        return true;
    }

    private TimeSpan PeriodOf(PlacedEffect effect) => PeriodOf(effect.Path);

    private Placement Standing(PlacedEffect effect)
    {
        var rest = new Placement(effect.Position, Quaternion.Identity, Vector3.One);
        return effect.Motion is { Moves: true } motion ? motion.At(rest, Show.Tempo, Show.Seconds) : rest;
    }

    private void Move(PlacedEffect effect, Vector3 position)
    {
        effect.Position = position;
        if (effect.Address != 0)
        {
            Stop(effect);
            Start(effect);
        }
    }

    private static void Stop(PlacedEffect effect)
    {
        if (effect.Address == 0)
        {
            return;
        }

        var instance = (VfxObject*)effect.Address;
        instance->CleanupRender();
        instance->Dtor(1);
        effect.Address = 0;
    }
}
