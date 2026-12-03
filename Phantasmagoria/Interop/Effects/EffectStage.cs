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
    private const long SettleMs = 200;

    private sealed class Playing(SceneEffect effect, long turn)
    {
        public SceneEffect Effect { get; set; } = effect;

        public long Turn { get; set; } = turn;

        // The cue firings already seen, so only a firing after this one plays it again.
        public int Shots { get; set; } = effect.Shots;

        // The game effect it plays, once started.
        public nint[] Addresses { get; set; } = [];

        public bool IsPlaying => Addresses.Length > 0;

        // When a dragged size or speed last changed, so the effect plays again once, after the slider rests.
        public long? RestartAfterMs { get; set; }

        // Asked to play while its recoloured or silenced copy is still being made. It starts once the copy is served.
        public bool Waiting { get; set; }
    }

    private readonly CapabilityRegistry capabilities;
    private readonly TransitionLog transitions;
    private readonly IDataManager data;
    private readonly CharacterEffectDetacher detacher;
    private readonly EffectRecolours recolours;
    private readonly QuietEffects quiet;
    private readonly IPluginLog log;
    private readonly delegate* unmanaged<VfxObject*, float, uint, VfxObject*> play;
    private readonly Dictionary<Guid, Playing> effects = [];
    private readonly HashSet<Guid> refused = [];
    private readonly HashSet<Guid> stillWanted = [];

    private IReadOnlyList<SceneEffect> lastSeen = [];
    private bool visible = true;

    public EffectStage(ISigScanner scanner, CapabilityRegistry capabilities, TransitionLog transitions, IDataManager data, CharacterEffectDetacher detacher, EffectRecolours recolours, QuietEffects quiet, IPluginLog log)
    {
        this.capabilities = capabilities;
        this.transitions = transitions;
        this.data = data;
        this.detacher = detacher;
        this.recolours = recolours;
        this.quiet = quiet;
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

    // What the stage holds, for debugging.
    public object Described => new
    {
        playing = effects.Values.Select(playing => new { playing.Effect.Path, playing.Effect.Name, playing.IsPlaying, playing.Waiting }),
        refused = refused.Count,
        visible,
    };

    public int TotalDestroyed { get; private set; }

    public int LoopRefreshes { get; private set; }

    private bool IsUsable => play != null && capabilities.IsUsable(CapabilityId.Effect);

    public bool Exists(string path) =>
        path.EndsWith(".avfx", StringComparison.OrdinalIgnoreCase) && data.FileExists(path);

    public TimeSpan PeriodOf(string path) => FollowsEffectLengths ? EffectLoop.PeriodOf(TimelineEndFrameOf(path)) : EffectLoop.UsualPeriod;

    public int? TimelineEndFrameOf(string path) => detacher.EndFrameOf(path) ?? recolours.EndFrameOf(path);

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

            Change(playing, effect);
        }
    }

    public void Tend(TimeSpan elapsed)
    {
        recolours.Serve(effects.Values.Select(playing => playing.Effect));
        quiet.Serve(effects.Values.Select(playing => playing.Effect));
        if (!visible || effects.Count == 0 || !IsUsable)
        {
            return;
        }

        var seconds = Show.Seconds;
        var restarted = false;
        foreach (var playing in effects.Values)
        {
            if (playing.Waiting)
            {
                Start(playing);
            }

            var turn = playing.Effect.Playback == EffectPlayback.Loop ? EffectLoop.TurnAt(seconds, PeriodOf(playing.Effect.Path)) : playing.Turn;
            if (playing.RestartAfterMs is { } due && Environment.TickCount64 >= due)
            {
                playing.RestartAfterMs = null;
                if (playing.IsPlaying)
                {
                    Restart(playing);
                }
            }
            else if (turn != playing.Turn)
            {
                playing.Turn = turn;
                Restart(playing);
                restarted = true;
            }
            else if (playing.IsPlaying && playing.Effect.Motion is { Moves: true } motion)
            {
                var standing = motion.At(Resting(playing.Effect), Show.Tempo, seconds);
                foreach (var address in playing.Addresses)
                {
                    var effect = (VfxObject*)address;
                    effect->Position = standing.Position;
                    effect->Rotation = standing.Rotation;
                }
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
                if (playing.Effect.Playback != EffectPlayback.OnCue)
                {
                    Start(playing);
                }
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
        if (visible && effect.Playback != EffectPlayback.OnCue)
        {
            Start(playing);
            if (!playing.IsPlaying && !playing.Waiting)
            {
                refused.Add(effect.Id);
                return;
            }

            TotalSpawned++;
        }

        effects[effect.Id] = playing;
    }

    // Colour, opacity and turn take on a playing effect. A new place or recolour plays it again, and a new size or speed once it settles.
    private void Change(Playing playing, SceneEffect effect)
    {
        var before = playing.Effect;
        var fired = effect.Playback == EffectPlayback.OnCue && effect.Shots > playing.Shots;
        playing.Effect = effect;
        playing.Shots = effect.Shots;
        if (!visible)
        {
            return;
        }

        if (effect.Playback != before.Playback)
        {
            playing.Turn = TurnNow(effect.Path);
            if (effect.Playback == EffectPlayback.OnCue)
            {
                Stop(playing);
            }
            else
            {
                Start(playing);
            }
        }

        var redrawn = before.Position != effect.Position || before.Drawn.Recolour != effect.Drawn.Recolour;
        if (fired || ((playing.IsPlaying || playing.Waiting) && redrawn))
        {
            playing.RestartAfterMs = null;
            Restart(playing);
            return;
        }

        if (before.Drawn.Size != effect.Drawn.Size || before.Drawn.Speed != effect.Drawn.Speed)
        {
            playing.RestartAfterMs = Environment.TickCount64 + SettleMs;
        }

        foreach (var address in playing.Addresses)
        {
            var drawn = (VfxObject*)address;
            if (before.Drawn.Colour != effect.Drawn.Colour)
            {
                drawn->Color = effect.Drawn.Colour;
            }

            if (before.Turn != effect.Turn || before.Motion != effect.Motion)
            {
                var standing = Standing(effect);
                drawn->Position = standing.Position;
                drawn->Rotation = standing.Rotation;
            }
        }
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
        if (playing.IsPlaying || play == null)
        {
            return;
        }

        string?[] paths = playing.Effect.Silenced ? [quiet.PathOf(playing.Effect.Path)]
            : playing.Effect.Drawn.Recolour is { } colour ? [recolours.PathOf(playing.Effect.Path, colour)]
            : [playing.Effect.Path];
        playing.Waiting = paths.Any(path => path is null);
        if (playing.Waiting)
        {
            return;
        }

        var started = new List<nint>();
        foreach (var path in paths)
        {
            if (Played(path!, playing.Effect) is { } effect)
            {
                started.Add(effect);
            }
        }

        playing.Addresses = [.. started];
        if (started.Count > 0)
        {
            capabilities.ConfirmSelfTest(CapabilityId.Effect);
        }
    }

    private nint? Played(string path, SceneEffect scene)
    {
        var effect = VfxObject.Create(path, Pool);
        if (effect == null)
        {
            return null;
        }

        effect->Update(0f);
        var standing = Standing(scene);
        var drawn = scene.Drawn;
        effect->Position = standing.Position;
        effect->Rotation = standing.Rotation;
        effect->Scale = drawn.Size;
        effect->Color = drawn.Colour;
        effect->Speed = drawn.Speed;
        effect->SomeFlags &= unchecked((byte)~WaitingToPlay);
        if (play(effect, 0f, WholeEffect) == null)
        {
            Release(effect);
            return null;
        }

        // Set again once playing, where colour is known to take hold. Size and speed only take at the start, so changing them restarts the effect.
        effect->Color = drawn.Colour;
        effect->Speed = drawn.Speed;
        return (nint)effect;
    }

    private void Stop(Playing playing)
    {
        playing.Waiting = false;
        foreach (var address in playing.Addresses)
        {
            Release((VfxObject*)address);
        }

        playing.Addresses = [];
    }

    private Placement Standing(SceneEffect effect)
    {
        var rest = Resting(effect);
        return effect.Motion is { Moves: true } motion ? motion.At(rest, Show.Tempo, Show.Seconds) : rest;
    }

    // A motion turns the effect on from the turn it was placed with.
    private static Placement Resting(SceneEffect effect) => Placement.At(effect.Position) with { Rotation = effect.Turn };

    private static void Release(VfxObject* effect)
    {
        effect->CleanupRender();
        effect->Dtor(1);
    }
}
