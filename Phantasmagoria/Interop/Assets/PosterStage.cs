using System.Numerics;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Staging;
using BgObject = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.BgObject;

namespace Phantasmagoria.Interop.Assets;

// The scene's posters: a picture on a plain panel, its scale the poster's width and height in yalms and its position
// the middle of its foot. A poster waits until its files are made and served, and goes when the scene drops it.
internal sealed unsafe class PosterStage(PosterAssets assets, MovingTextures moving, CapabilityRegistry capabilities, TransitionLog transitions, IPluginLog log) : ISceneStage
{
    private sealed record Placed(nint Address, SceneFurnishing Item);

    private readonly Dictionary<Guid, Placed> placed = [];
    private List<SceneFurnishing> wanted = [];
    private bool visible = true;
    private float presence = 1f;

    public ShowTime Show { get; set; } = new();

    public Func<bool> FlashingGranted { get; set; } = () => false;

    public int LiveCount => placed.Count;

    public nint AddressOf(Guid id) => placed.TryGetValue(id, out var poster) ? poster.Address : 0;

    public float Presence
    {
        get => presence;
        set
        {
            if (presence != value)
            {
                presence = value;
                foreach (var poster in placed.Values)
                {
                    Place(poster);
                }
            }
        }
    }

    private static bool CanCreate => BgObject.MemberFunctionPointers.Create != null;

    public void Reconcile(IReadOnlyList<SceneFurnishing> furnishings)
    {
        wanted = [.. furnishings.Where(item => item.Model.IsPoster)];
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
            }
        }
    }

    // Each frame: the posters still to make are made once their files are served.
    public void Tend(TimeSpan elapsed)
    {
        if (!capabilities.IsUsable(CapabilityId.Furnishing) || !CanCreate)
        {
            return;
        }

        assets.Serve(wanted.Select(item => item.Model.Picture!).ToHashSet());
        foreach (var item in wanted.Where(item => !placed.ContainsKey(item.Id)))
        {
            if (assets.ModelOf(item.Model.Picture!) is { } model && assets.Shape is { } shape)
            {
                Create(item, model, shape);
            }
        }

        var movingCount = 0;
        foreach (var poster in placed.Values)
        {
            if (visible && poster.Item.Motion is { Moves: true } && movingCount++ < Motion.MostMovingFurnishings)
            {
                Place(poster);
            }
        }

        moving.Play(placed.Values.Select(poster => (poster.Address, 1)), Show.Seconds, FlashingGranted());
    }

    public void SetVisible(bool shouldBeVisible)
    {
        if (visible == shouldBeVisible)
        {
            return;
        }

        visible = shouldBeVisible;
        foreach (var poster in placed.Values)
        {
            SceneryFunctions.SetVisible((BgObject*)poster.Address, shouldBeVisible);
        }
    }

    public void DestroyAll(string cause)
    {
        transitions.Record($"posters — {cause}", LiveCount);
        wanted = [];
        if (placed.Count > 0)
        {
            log.Information("Taking down {Count} posters: {Cause}", placed.Count, cause);
            foreach (var (id, existing) in placed.ToArray())
            {
                Destroy(id, existing);
            }
        }

        moving.Play([], Show.Seconds, false);
        assets.Serve(new HashSet<string>());
        visible = true;
    }

    // The posters showing a picture that was taken down: they come down at once and are made again only if it returns.
    public void Unpicture(IReadOnlyCollection<string> gone)
    {
        foreach (var (id, existing) in placed.Where(pair => gone.Contains(pair.Value.Item.Model.Picture!)).ToArray())
        {
            Destroy(id, existing);
        }

        moving.Play(placed.Values.Select(poster => (poster.Address, 1)), Show.Seconds, FlashingGranted());

        foreach (var digest in gone)
        {
            assets.Forget(digest);
        }
    }

    private void Create(SceneFurnishing item, string model, PosterAssets.Template shape)
    {
        var created = SceneryFunctions.Create(model, Standing(item, shape), presence);
        if (created == null)
        {
            return;
        }

        if (!visible)
        {
            SceneryFunctions.SetVisible(created, false);
        }

        placed[item.Id] = new Placed((nint)created, item);
    }

    private void Place(Placed poster)
    {
        if (assets.Shape is { } shape)
        {
            SceneryFunctions.Place((BgObject*)poster.Address, Standing(poster.Item, shape), presence);
        }
    }

    // The panel is stretched to the poster's size and moved so the middle of its foot is where the poster stands.
    private Placement Standing(SceneFurnishing item, PosterAssets.Template shape)
    {
        var at = item.Motion is { Moves: true } motion ? motion.At(item.Placement, Show.Tempo, Show.Seconds) : item.Placement;
        var stretch = new Vector3(at.Scale.X / shape.Size.X, at.Scale.Y / shape.Size.Y, 1f);
        var foot = new Vector3(shape.Centre.X, shape.Centre.Y - (shape.Size.Y / 2f), shape.Centre.Z) * stretch;
        return new Placement(at.Position - Vector3.Transform(foot * MathF.Max(presence, 0.01f), at.Rotation), at.Rotation, stretch);
    }

    private void Destroy(Guid id, Placed existing)
    {
        SceneryFunctions.Destroy((BgObject*)existing.Address);
        placed.Remove(id);
    }
}
