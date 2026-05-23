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
    private const string Pool = "Client.System.Scheduler.Instance.VfxObject";
    private const byte WaitingToPlay = 0x08;
    private const uint WholeEffect = uint.MaxValue;

    private sealed class Playing(SceneEffect effect, long turn)
    {
        public SceneEffect Effect { get; set; } = effect;

        public long Turn { get; set; } = turn;

        public nint Address { get; set; }
    }

    private readonly CapabilityRegistry capabilities;
    private readonly TransitionLog transitions;
    private readonly IDataManager data;
    private readonly CharacterEffectDetacher detacher;
    private readonly IPluginLog log;
    private readonly delegate* unmanaged<VfxObject*, float, uint, VfxObject*> play;
    private readonly Dictionary<Guid, Playing> effects = [];
    private readonly HashSet<Guid> refused = [];
    private readonly HashSet<Guid> stillWanted = [];
    private IReadOnlyList<SceneEffect> lastSeen = [];
    private bool visible = true;

    public EffectStage(ISigScanner scanner, CapabilityRegistry capabilities, TransitionLog transitions, IDataManager data, CharacterEffectDetacher detacher, IPluginLog log)
    {
        this.capabilities = capabilities;
        this.transitions = transitions;
        this.data = data;
        this.detacher = detacher;
        this.log = log;
        if (!scanner.TryScanText(Signatures.StaticEffectPlay, out var address))
        {
            capabilities.Report(CapabilityId.Effect, CapabilityState.SignatureMissing);
            return;
        }

        play = (delegate* unmanaged<VfxObject*, float, uint, VfxObject*>)address;
        capabilities.Report(CapabilityId.Effect, CapabilityState.AwaitingSelfTest);
    }

    public ShowTime Show { get; set; } = new();

    public bool FollowsEffectLengths { get; set; }

    public int LiveCount => effects.Count;

    public int TotalSpawned { get; private set; }

    public int TotalDestroyed { get; private set; }

    public int LoopRefreshes { get; private set; }

    private bool IsUsable => play != null && capabilities.IsUsable(CapabilityId.Effect);

    public bool Exists(string path) =>
        path.EndsWith(".avfx", StringComparison.OrdinalIgnoreCase) && data.FileExists(path);

    public TimeSpan PeriodOf(string path) =>
        FollowsEffectLengths ? EffectLoop.PeriodOf(detacher.EndFrameOf(path)) : EffectLoop.UsualPeriod;

    public int? TimelineEndFrameOf(string path) => detacher.EndFrameOf(path);

    public void Reconcile(IReadOnlyList<SceneEffect> wanted)
    {
        if (ReferenceEquals(wanted, lastSeen) || !IsUsable)
        {
            return;
        }

        lastSeen = wanted;
        stillWanted.Clear();
        foreach (var effect in wanted)
        {
            stillWanted.Add(effect.Id);
        }

        foreach (var (id, playing) in effects.ToArray())
        {
            if (!stillWanted.Contains(id))
            {
                Drop(id, playing);
            }
        }

        foreach (var effect in wanted)
        {
            if (!effects.TryGetValue(effect.Id, out var playing))
            {
                if (!refused.Contains(effect.Id))
                {
                    Begin(effect);
                }

                continue;
            }

            if (!string.Equals(playing.Effect.Path, effect.Path, StringComparison.Ordinal))
            {
                Drop(effect.Id, playing);
                if (!refused.Contains(effect.Id))
                {
                    Begin(effect);
                }

                continue;
            }

            var moved = playing.Effect.Position != effect.Position;
            playing.Effect = effect;
            if (moved && visible)
            {
                Restart(playing);
            }
        }
    }

    public void Tend(TimeSpan elapsed)
    {
        if (!visible || effects.Count == 0 || !IsUsable)
        {
            return;
        }

        var seconds = Show.Seconds;
        var restarted = false;
        foreach (var playing in effects.Values)
        {
            var turn = EffectLoop.TurnAt(seconds, PeriodOf(playing.Effect.Path));
            if (turn != playing.Turn)
            {
                playing.Turn = turn;
                Restart(playing);
                restarted = true;
            }
            else if (playing.Address != 0 && playing.Effect.Motion is { Moves: true } motion)
            {
                var standing = motion.At(Placement.At(playing.Effect.Position), Show.Tempo, seconds);
                var effect = (VfxObject*)playing.Address;
                effect->Position = standing.Position;
                effect->Rotation = standing.Rotation;
            }
        }

        if (restarted)
        {
            LoopRefreshes++;
        }
    }

    public void SetVisible(bool shouldBeVisible)
    {
        if (visible == shouldBeVisible)
        {
            return;
        }

        visible = shouldBeVisible;
        foreach (var playing in effects.Values)
        {
            if (shouldBeVisible)
            {
                playing.Turn = TurnNow(playing.Effect.Path);
                Start(playing);
            }
            else
            {
                Stop(playing);
            }
        }
    }

    public void DestroyAll(string cause)
    {
        transitions.Record($"effects — {cause}", LiveCount);
        if (effects.Count > 0)
        {
            log.Information("Destroying {Count} effects: {Cause}", effects.Count, cause);
        }

        foreach (var playing in effects.Values)
        {
            Stop(playing);
            TotalDestroyed++;
        }

        effects.Clear();
        refused.Clear();
        lastSeen = [];
        detacher.ForgetAll();
        visible = true;
    }

    private void Begin(SceneEffect effect)
    {
        if (!Exists(effect.Path))
        {
            refused.Add(effect.Id);
            return;
        }

        detacher.Track(effect.Path);
        var playing = new Playing(effect, TurnNow(effect.Path));
        if (visible)
        {
            Start(playing);
            if (playing.Address == 0)
            {
                refused.Add(effect.Id);
                return;
            }

            TotalSpawned++;
            capabilities.ConfirmSelfTest(CapabilityId.Effect);
        }

        effects[effect.Id] = playing;
    }

    private long TurnNow(string path) => EffectLoop.TurnAt(Show.Seconds, PeriodOf(path));

    private void Drop(Guid id, Playing playing)
    {
        Stop(playing);
        effects.Remove(id);
        TotalDestroyed++;
    }

    private void Restart(Playing playing)
    {
        Stop(playing);
        Start(playing);
    }

    private void Start(Playing playing)
    {
        if (playing.Address != 0 || play == null)
        {
            return;
        }

        var effect = VfxObject.Create(playing.Effect.Path, Pool);
        if (effect == null)
        {
            return;
        }

        effect->Update(0f);
        var standing = Standing(playing.Effect);
        effect->Position = standing.Position;
        effect->Rotation = standing.Rotation;
        effect->Scale = Vector3.One;
        effect->SomeFlags &= unchecked((byte)~WaitingToPlay);
        if (play(effect, 0f, WholeEffect) == null)
        {
            Release(effect);
            return;
        }

        playing.Address = (nint)effect;
    }

    private void Stop(Playing playing)
    {
        if (playing.Address == 0)
        {
            return;
        }

        Release((VfxObject*)playing.Address);
        playing.Address = 0;
    }

    private Placement Standing(SceneEffect effect)
    {
        var rest = Placement.At(effect.Position);
        return effect.Motion is { Moves: true } motion ? motion.At(rest, Show.Tempo, Show.Seconds) : rest;
    }

    private static void Release(VfxObject* effect)
    {
        effect->CleanupRender();
        effect->Dtor(1);
    }
}
