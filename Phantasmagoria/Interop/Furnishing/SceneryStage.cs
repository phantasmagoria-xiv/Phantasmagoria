using System.Numerics;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Staging;
using BgObject = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.BgObject;

namespace Phantasmagoria.Interop.Furnishing;

// The scene's scenery: the furnishings that name a zone model rather than a housing item. Housing items are the
// furnishing stage's. Scenery that the catalogue has not yet read waits, and scenery it does not list is never made.
// Scenery the host made solid gets a collider of its own while it is shown.
internal sealed unsafe class SceneryStage(SceneryCatalogue catalogue, CapabilityRegistry capabilities, TransitionLog transitions, IPluginLog log) : ISceneStage
{
    private sealed record Placed(nint Address, SceneFurnishing Item, SceneryCollider.Made? Solid = null);

    private readonly Dictionary<Guid, Placed> placed = [];
    private readonly HashSet<Guid> refused = [];
    private readonly Holograms holograms = new();
    private IReadOnlyList<SceneFurnishing>? given;
    private List<SceneFurnishing> wanted = [];
    private bool waitingForTheCatalogue;
    private bool visible = true;
    private float presence = 1f;

    public ShowTime Show { get; set; } = new();

    public int LiveCount => placed.Count;

    public int Refused => refused.Count;

    // Scenery still on its way: waiting for the catalogue, or made and still loading its model.
    public int Loading =>
        (waitingForTheCatalogue ? wanted.Count(item => !placed.ContainsKey(item.Id) && !refused.Contains(item.Id)) : 0)
        + (visible ? placed.Values.Count(model => !SceneryFunctions.IsLoaded((BgObject*)model.Address)) : 0);

    public nint AddressOf(Guid id) => placed.TryGetValue(id, out var model) ? model.Address : 0;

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

    public void Reconcile(IReadOnlyList<SceneFurnishing> furnishings)
    {
        if ((ReferenceEquals(furnishings, given) && !waitingForTheCatalogue) || !capabilities.IsUsable(CapabilityId.Furnishing) || !CanCreate)
        {
            return;
        }

        given = furnishings;
        wanted = [.. furnishings.Where(item => item.Model.IsScenery)];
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
                Solidify(id);
            }
        }

        waitingForTheCatalogue = false;
        foreach (var item in wanted.Where(item => !placed.ContainsKey(item.Id) && !refused.Contains(item.Id)))
        {
            switch (catalogue.Allows(item.Model))
            {
                case null:
                    waitingForTheCatalogue = true;
                    break;
                case false:
                    refused.Add(item.Id);
                    break;
                default:
                    Create(item);
                    break;
            }
        }
    }

    public void Tend(TimeSpan elapsed)
    {
        foreach (var model in placed.Values)
        {
            holograms.Tend(model.Item.Id, model.Item.Hologram, Show.Seconds, [model.Address]);
        }

        if (waitingForTheCatalogue && catalogue.IsReady && given is not null)
        {
            Reconcile(given);
        }

        if (!visible)
        {
            return;
        }

        var moving = 0;
        foreach (var model in placed.Values)
        {
            if (model.Item.Motion is { Moves: true } && moving++ < Motion.MostMovingFurnishings)
            {
                Place(model);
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
        foreach (var (id, model) in placed.ToArray())
        {
            SceneryFunctions.SetVisible((BgObject*)model.Address, shouldBeVisible);
            Solidify(id);
        }
    }

    public void DestroyAll(string cause)
    {
        transitions.Record($"scenery — {cause}", LiveCount);
        given = null;
        wanted = [];
        refused.Clear();
        waitingForTheCatalogue = false;
        if (placed.Count > 0)
        {
            log.Information("Destroying {Count} scenery models: {Cause}", placed.Count, cause);
            foreach (var (id, existing) in placed.ToArray())
            {
                Destroy(id, existing);
            }
        }

        visible = true;
    }

    private void Create(SceneFurnishing item)
    {
        var model = SceneryFunctions.Create(item.Model.ScenePath!, Standing(item), presence);
        if (model == null)
        {
            refused.Add(item.Id);
            return;
        }

        if (!visible)
        {
            SceneryFunctions.SetVisible(model, false);
        }

        placed[item.Id] = new Placed((nint)model, item);
        Solidify(item.Id);
    }

    private void Place(Placed model)
    {
        SceneryFunctions.Place((BgObject*)model.Address, Standing(model.Item), presence);
        if (model.Solid is { } solid)
        {
            SceneryCollider.Place(solid, Standing(model.Item), presence);
        }
    }

    private void Solidify(Guid id)
    {
        var model = placed[id];
        var wanted = visible && model.Item.Collides;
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

        var path = model.Item.Model.ScenePath!;
        var (min, max) = catalogue.BoundsOf(path) ?? (-Vector3.One / 2, Vector3.One / 2);
        placed[id] = model with { Solid = SceneryCollider.Add(catalogue.CollisionOf(path), min, max, Standing(model.Item), presence) };
    }

    private Placement Standing(SceneFurnishing item) =>
        item.Motion is { Moves: true } motion ? motion.At(item.Placement, Show.Tempo, Show.Seconds) : item.Placement;

    private void Destroy(Guid id, Placed existing)
    {
        if (existing.Solid is { } solid)
        {
            SceneryCollider.Remove(solid);
        }

        SceneryFunctions.Destroy((BgObject*)existing.Address);
        placed.Remove(id);
    }
}
