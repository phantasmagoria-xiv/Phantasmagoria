using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Staging;
using BgObject = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.BgObject;

namespace Phantasmagoria.Interop.Assets;

// The scene's own models. A model with frames is one game object per frame, only the current one shown, so its shape
// changes without any model being swapped under the game. A solid one gets a box collider around its bounds.
internal sealed unsafe class ModelStage(ModelAssets assets, MovingTextures moving, CapabilityRegistry capabilities, TransitionLog transitions, IPluginLog log) : ISceneStage
{
    private sealed record Placed(nint[] Frames, ModelAssets.Made Made, SceneFurnishing Item, SceneryCollider.Made? Solid = null)
    {
        public int Showing { get; set; }
    }

    private readonly Dictionary<Guid, Placed> placed = [];
    private readonly Holograms holograms = new();
    private List<SceneFurnishing> wanted = [];
    private bool visible = true;
    private float presence = 1f;
    private int zonesSeen;

    public ShowTime Show { get; set; } = new();

    public SubStages SubStages { get; set; } = new();

    public Func<bool> FlashingGranted { get; set; } = () => false;

    public Func<FlashLimit> FlashLimitChosen { get; set; } = () => default;

    public int LiveCount => placed.Count;

    public nint AddressOf(Guid id) => placed.TryGetValue(id, out var model) ? model.Frames[model.Showing] : 0;

    public float Presence
    {
        get => presence;
        set
        {
            if (presence != value)
            {
                presence = value;
                foreach (var model in placed.Values)
                {
                    Place(model);
                }
            }
        }
    }

    private static bool CanCreate => BgObject.MemberFunctionPointers.Create != null;

    private static ModelAssets.Look LookOf(SceneFurnishing item) => new(item.Model.Shape!, item.Model.Picture, item.Model.Tint);

    public void Reconcile(IReadOnlyList<SceneFurnishing> furnishings)
    {
        wanted = [.. furnishings.Where(item => item.Model.IsMade)];
        var wantedById = wanted.ToDictionary(item => item.Id);
        foreach (var (id, existing) in placed.ToArray())
        {
            if (!wantedById.TryGetValue(id, out var item) || item.Model != existing.Item.Model)
            {
                Destroy(id, existing);
            }
            else if (item != existing.Item)
            {
                placed[id] = existing with { Item = item };
                Place(placed[id]);
                ShowFrames(placed[id]);
                Solidify(id);
            }
        }
    }

    public void Tend(TimeSpan elapsed)
    {
        FollowTheZones();
        foreach (var model in placed.Values)
        {
            holograms.Tend(model.Item.Id, model.Item.Hologram, Show.Seconds, model.Frames);
        }

        if (!capabilities.IsUsable(CapabilityId.Furnishing) || !CanCreate)
        {
            return;
        }

        assets.Serve(wanted.Select(LookOf));
        foreach (var item in wanted.Where(item => !placed.ContainsKey(item.Id)))
        {
            if (assets.MadeOf(LookOf(item)) is { } made)
            {
                Create(item, made);
            }
        }

        var movingCount = 0;
        foreach (var model in placed.Values)
        {
            if (IsShown(model.Item) && model.Item.Motion is { Moves: true } && movingCount++ < Motion.MostMovingFurnishings)
            {
                Place(model);
            }

            var frame = model.Made.Shape.FrameAt(Show.Seconds);
            if (frame != model.Showing)
            {
                model.Showing = frame;
                ShowFrames(model);
            }
        }

        moving.Play(placed.Values.SelectMany(model => model.Frames.Select(frame => (frame, 1))), Show.Seconds, FlashingGranted(), FlashLimitChosen());
    }

    public void SetVisible(bool shouldBeVisible)
    {
        if (visible == shouldBeVisible)
        {
            return;
        }

        visible = shouldBeVisible;
        foreach (var (id, model) in placed.ToArray())
        {
            ShowFrames(model);
            Solidify(id);
        }
    }

    // A zone's models grow in as its content is let in and shrink away as it is shut out, then stay hidden until let in again.
    private void FollowTheZones()
    {
        if (zonesSeen == SubStages.Changes)
        {
            return;
        }

        zonesSeen = SubStages.Changes;
        foreach (var (id, model) in placed.Where(pair => pair.Value.Item.Zone is not null).ToArray())
        {
            Place(model);
            ShowFrames(model);
            Solidify(id);
        }
    }

    private bool IsShown(SceneFurnishing item) => visible && SubStages.PresenceOf(item.Zone) > 0f;

    private float PresenceOf(SceneFurnishing item) => presence * SubStages.PresenceOf(item.Zone);

    public void DestroyAll(string cause)
    {
        transitions.Record($"models — {cause}", LiveCount);
        wanted = [];
        if (placed.Count > 0)
        {
            log.Information("Taking down {Count} models: {Cause}", placed.Count, cause);
            foreach (var (id, existing) in placed.ToArray())
            {
                Destroy(id, existing);
            }
        }

        moving.Play([], Show.Seconds, false, FlashLimit.None);
        assets.Serve([]);
        visible = true;
    }

    // Models made from a shape or picture that was taken down come down at once.
    public void TakeDown(IReadOnlyCollection<string> gone)
    {
        foreach (var (id, existing) in placed.Where(pair => gone.Contains(pair.Value.Item.Model.Shape!) || (pair.Value.Item.Model.Picture is { } picture && gone.Contains(picture))).ToArray())
        {
            Destroy(id, existing);
        }

        foreach (var digest in gone)
        {
            assets.Forget(digest);
        }
    }

    private void Create(SceneFurnishing item, ModelAssets.Made made)
    {
        var frames = new nint[made.Frames.Length];
        for (var index = 0; index < frames.Length; index++)
        {
            var created = SceneryFunctions.Create(made.Frames[index], Standing(item), PresenceOf(item));
            if (created == null)
            {
                foreach (var done in frames.Take(index))
                {
                    SceneryFunctions.Destroy((BgObject*)done);
                }

                return;
            }

            frames[index] = (nint)created;
        }

        var model = new Placed(frames, made, item) { Showing = made.Shape.FrameAt(Show.Seconds) };
        placed[item.Id] = model;
        ShowFrames(model);
        Solidify(item.Id);
    }

    private void ShowFrames(Placed model)
    {
        for (var index = 0; index < model.Frames.Length; index++)
        {
            SceneryFunctions.SetVisible((BgObject*)model.Frames[index], IsShown(model.Item) && index == model.Showing);
        }
    }

    private void Place(Placed model)
    {
        foreach (var frame in model.Frames)
        {
            SceneryFunctions.Place((BgObject*)frame, Standing(model.Item), PresenceOf(model.Item));
        }

        if (model.Solid is { } solid)
        {
            SceneryCollider.Place(solid, Standing(model.Item), PresenceOf(model.Item));
        }
    }

    private void Solidify(Guid id)
    {
        var model = placed[id];
        var wanted = IsShown(model.Item) && model.Item.Collides;
        if (wanted == model.Solid is not null)
        {
            return;
        }

        if (model.Solid is { } solid)
        {
            SceneryCollider.Remove(solid);
            placed[id] = model with { Solid = null };
            return;
        }

        var (min, max) = model.Made.Shape.Bounds();
        placed[id] = model with { Solid = SceneryCollider.Add(null, min, max, Standing(model.Item), PresenceOf(model.Item)) };
    }

    private Placement Standing(SceneFurnishing item) =>
        item.Motion is { Moves: true } motion ? motion.At(item.Placement, Show.Tempo, Show.Seconds) : item.Placement;

    private void Destroy(Guid id, Placed existing)
    {
        if (existing.Solid is { } solid)
        {
            SceneryCollider.Remove(solid);
        }

        foreach (var frame in existing.Frames)
        {
            SceneryFunctions.Destroy((BgObject*)frame);
        }

        placed.Remove(id);
    }
}
