using System.Numerics;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Text;
using Phantasmagoria.Interop.Cameras;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Staging;
using BgObject = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.BgObject;

namespace Phantasmagoria.Interop.Assets;

// The scene's posters and signs: a picture on a plain panel, its position the middle of its foot. A poster's scale is
// its width and height in yalms. A sign is sized by its words, and its scale stretches that. Each waits until its files
// are made and served, and goes when the scene drops it. A sign may turn each frame to face whoever is looking.
internal sealed unsafe class PosterStage(PosterAssets assets, SignPanels signs, MovingTextures moving, CapabilityRegistry capabilities, TransitionLog transitions, IPluginLog log) : ISceneStage
{
    // A sign whose letters light themselves has a second panel, of the letters alone, just in front of the first.
    private sealed record Placed(nint Address, SceneFurnishing Item, nint Lit = 0);

    // How far in front the letters' own panel stands, in yalms: enough that the two never flicker through each other.
    private const float LitInFront = 0.004f;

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
        wanted = [.. furnishings.Where(item => item.Model.PanelDrawing is not null)];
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
                Reveal(placed[id]);
            }
        }
    }

    // Each frame: the posters still to make are made once their files are served.
    public void Tend(TimeSpan elapsed)
    {
        FollowTheZones();
        foreach (var poster in placed.Values)
        {
            holograms.Tend(poster.Item.Id, poster.Item.Hologram, Show.Seconds, [poster.Address, poster.Lit]);
        }

        if (!capabilities.IsUsable(CapabilityId.Furnishing) || !CanCreate)
        {
            return;
        }

        assets.Serve(wanted.SelectMany(Drawings).ToHashSet());
        foreach (var item in wanted.Where(item => !placed.ContainsKey(item.Id)))
        {
            if (item.Model.Text is { } sign && signs.YalmsOf(sign) is null)
            {
                continue;
            }

            var lit = item.Model.Text is { LightsItself: true } shining ? assets.ModelOf(shining.LitDrawing, shining.Shine) : null;
            if (assets.ModelOf(item.Model.PanelDrawing!) is { } model && (lit is not null || item.Model.Text is not { LightsItself: true }) && assets.Shape is { } shape)
            {
                Create(item, model, lit, shape);
            }
        }

        var movingCount = 0;
        var viewer = visible && placed.Values.Any(Turns) ? GameCamera.Position() : null;
        foreach (var poster in placed.Values.Where(poster => IsShown(poster.Item)))
        {
            if ((poster.Item.Motion is { Moves: true } && movingCount++ < Motion.MostMovingFurnishings) || (viewer is not null && Turns(poster)))
            {
                Place(poster, viewer);
            }
        }

        moving.Play(placed.Values.Select(poster => (poster.Address, 1)), Show.Seconds, FlashingGranted(), FlashLimitChosen());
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
            Reveal(poster);
        }
    }

    // A zone's posters and signs grow in as its content is let in and shrink away as it is shut out, then stay hidden until let in again.
    private void FollowTheZones()
    {
        if (zonesSeen == SubStages.Changes)
        {
            return;
        }

        zonesSeen = SubStages.Changes;
        foreach (var poster in placed.Values.Where(poster => poster.Item.Zone is not null))
        {
            Place(poster);
            Reveal(poster);
        }
    }

    private bool IsShown(SceneFurnishing item) => visible && SubStages.PresenceOf(item.Zone) > 0f;

    private float PresenceOf(SceneFurnishing item) => presence * SubStages.PresenceOf(item.Zone);

    private void Reveal(Placed poster)
    {
        SceneryFunctions.SetVisible((BgObject*)poster.Address, IsShown(poster.Item));
        if (poster.Lit != 0)
        {
            SceneryFunctions.SetVisible((BgObject*)poster.Lit, IsShown(poster.Item));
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

        moving.Play([], Show.Seconds, false, FlashLimit.None);
        assets.Serve(new HashSet<string>());
        visible = true;
    }

    // The posters showing a picture that was taken down: they come down at once and are made again only if it returns.
    public void Unpicture(IReadOnlyCollection<string> gone)
    {
        foreach (var (id, existing) in placed.Where(pair => pair.Value.Item.Model is { IsPoster: true, Picture: { } picture } && gone.Contains(picture)).ToArray())
        {
            Destroy(id, existing);
        }

        moving.Play(placed.Values.Select(poster => (poster.Address, 1)), Show.Seconds, FlashingGranted(), FlashLimitChosen());

        foreach (var digest in gone)
        {
            assets.Forget(digest);
        }
    }

    private static IEnumerable<string> Drawings(SceneFurnishing item) =>
        item.Model.Text is { LightsItself: true } sign ? [sign.Drawing, sign.LitDrawing] : [item.Model.PanelDrawing!];

    private void Create(SceneFurnishing item, string model, string? litModel, PosterAssets.Template shape)
    {
        var created = SceneryFunctions.Create(model, Standing(item, shape), PresenceOf(item));
        if (created == null)
        {
            return;
        }

        var lit = litModel is null ? null : SceneryFunctions.Create(litModel, Standing(item, shape, inFront: true), PresenceOf(item));
        foreach (var made in new[] { (nint)created, (nint)lit }.Where(made => made != 0 && !IsShown(item)))
        {
            SceneryFunctions.SetVisible((BgObject*)made, false);
        }

        placed[item.Id] = new Placed((nint)created, item, (nint)lit);
    }

    private static bool Turns(Placed poster) => poster.Item.Model.Text is { FacesViewer: true };

    private void Place(Placed poster, Vector3? viewer = null)
    {
        if (assets.Shape is { } shape)
        {
            SceneryFunctions.Place((BgObject*)poster.Address, Standing(poster.Item, shape, viewer), PresenceOf(poster.Item));
            if (poster.Lit != 0)
            {
                SceneryFunctions.Place((BgObject*)poster.Lit, Standing(poster.Item, shape, viewer, inFront: true), PresenceOf(poster.Item));
            }
        }
    }

    // The panel is stretched to the poster's size and moved so the middle of its foot is where the poster stands. A sign
    // facing the viewer turns about its foot, upright, toward where the camera is.
    private Placement Standing(SceneFurnishing item, PosterAssets.Template shape, Vector3? viewer = null, bool inFront = false)
    {
        var at = item.Motion is { Moves: true } motion ? motion.At(item.Placement, Show.Tempo, Show.Seconds) : item.Placement;
        var size = item.Model.Text is { } sign ? (signs.YalmsOf(sign) ?? Vector2.One) * new Vector2(at.Scale.X, at.Scale.Y) : new Vector2(at.Scale.X, at.Scale.Y);
        if (viewer is { } eye && item.Model.Text is { FacesViewer: true } && eye - at.Position is { } toward && (toward.X * toward.X) + (toward.Z * toward.Z) > 1e-4f)
        {
            at = at with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(toward.X, toward.Z) + FacingTurn) };
        }

        var stretch = new Vector3(size.X / shape.Size.X, size.Y / shape.Size.Y, 1f);
        var foot = new Vector3(shape.Centre.X, shape.Centre.Y - (shape.Size.Y / 2f), shape.Centre.Z) * stretch;
        var forward = inFront ? Vector3.Transform(Vector3.UnitZ * LitInFront, at.Rotation) : Vector3.Zero;
        return new Placement(at.Position + forward - Vector3.Transform(foot * MathF.Max(PresenceOf(item), 0.01f), at.Rotation), at.Rotation, stretch);
    }

    // How far the panel must turn beyond pointing its front along the way to the viewer.
    private const float FacingTurn = 0f;

    private void Destroy(Guid id, Placed existing)
    {
        SceneryFunctions.Destroy((BgObject*)existing.Address);
        if (existing.Lit != 0)
        {
            SceneryFunctions.Destroy((BgObject*)existing.Lit);
        }

        placed.Remove(id);
    }
}
