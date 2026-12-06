using System.Numerics;
using System.Text;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine.Group;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Assets;
using Phantasmagoria.Interop.Staging;
using BgObject = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.BgObject;
using InstanceType = FFXIVClientStructs.FFXIV.Client.LayoutEngine.InstanceType;
using LayoutTransform = FFXIVClientStructs.FFXIV.Client.LayoutEngine.Transform;

namespace Phantasmagoria.Interop.Furnishing;

internal sealed unsafe class FurnishingStage(
    SharedGroupFunctions functions,
    FurnishingCatalogue catalogue,
    CoveredItems covered,
    MovingTextures moving,
    CapabilityRegistry capabilities,
    TransitionLog transitions,
    IPluginLog log) : ISceneStage
{
    private const float SmallestScale = 0.01f;

    // A state someone walks in on has usually long since settled, so its animation is entered no further than this.
    private const long FurthestIntoAStateMs = 60_000;

    private sealed record Placed(nint Address, SceneFurnishing Item)
    {
        public int? StateShown { get; set; }

        // Our copy of the covered part, standing in for it, and the model it was made with.
        public nint Worn { get; set; }

        public string? WornModel { get; set; }

        // Every item is made undyed.
        public int DyeShown { get; set; }

        public bool Active { get; set; } = true;
    }

    private readonly Dictionary<Guid, Placed> placed = [];
    private readonly Holograms holograms = new();
    private readonly HashSet<Guid> refused = [];
    private readonly Dictionary<Guid, int> tried = [];
    private readonly List<Guid> leftToThemselves = [];
    private bool saidAStateWouldNotPlay;
    private bool saidStatesAreListedOtherwise;
    private bool saidADyeWouldNotTake;
    private IReadOnlyList<SceneFurnishing>? realised;
    private bool visible = true;
    private float presence = 1f;
    private int zonesSeen;

    public ShowTime Show { get; set; } = new();

    public SubStages SubStages { get; set; } = new();

    public Func<bool> FlashingGranted { get; set; } = () => false;

    public Func<FlashLimit> FlashLimitChosen { get; set; } = () => default;

    public int LiveCount => placed.Count;

    public nint AddressOf(Guid id) => placed.TryGetValue(id, out var furnishing) ? furnishing.Address : 0;

    public int? DyeGivenTo(Guid id) => placed.TryGetValue(id, out var furnishing) ? furnishing.DyeShown : null;

    // Furnishings cannot be made translucent, so they grow into place and shrink away instead.
    public float Presence
    {
        get => presence;
        set
        {
            if (presence == value)
            {
                return;
            }

            presence = value;
            foreach (var furnishing in placed.Values)
            {
                Place(furnishing);
            }
        }
    }

    public int LoadedCount { get; private set; }

    public int TotalSpawned { get; private set; }

    public int TotalDestroyed { get; private set; }

    public int FailedSpawns { get; private set; }

    public int KeptOutByTheAllowlist { get; private set; }

    public void Reconcile(IReadOnlyList<SceneFurnishing> wanted)
    {
        if (ReferenceEquals(wanted, realised) || !capabilities.IsUsable(CapabilityId.Furnishing))
        {
            return;
        }

        realised = wanted;
        var wantedById = wanted.ToDictionary(item => item.Id);

        foreach (var (id, existing) in placed.ToArray())
        {
            if (!wantedById.TryGetValue(id, out var item) || item.Model != existing.Item.Model)
            {
                Destroy(id, existing);
            }
            else if (item != existing.Item)
            {
                Move(existing, item);
            }
        }

        foreach (var item in wanted)
        {
            if (!placed.ContainsKey(item.Id) && !refused.Contains(item.Id))
            {
                Create(item);
            }
        }
    }

    public void Tend(TimeSpan elapsed)
    {
        FollowTheZones();
        var loaded = 0;
        var moving = 0;
        foreach (var furnishing in placed.Values)
        {
            if (IsShown(furnishing.Item) && furnishing.Item.Motion is { Moves: true } && moving < Motion.MostMovingFurnishings)
            {
                moving++;
                Place(furnishing);
            }

            var instance = (SharedGroupLayoutInstance*)furnishing.Address;
            if (!SharedGroupFunctions.IsLoaded(instance))
            {
                continue;
            }

            loaded++;
            instance->Instances.SetCollidersActive(IsShown(furnishing.Item) && furnishing.Item.Collides);
            holograms.Tend(furnishing.Item.Id, furnishing.Item.Hologram, Show.Seconds, PartsOf(instance, furnishing.Worn));
            if (furnishing.DyeShown != furnishing.Item.Dye && PartsHaveLoaded(instance))
            {
                Dye(furnishing, instance);
            }

            var wanted = StateWantedOf(furnishing);
            if (wanted?.Index != furnishing.StateShown)
            {
                Switch(furnishing, instance, wanted);
            }
        }

        MakeAfreshThoseLeftToThemselves();
        Cover();
        LoadedCount = loaded;
        if (loaded > 0)
        {
            capabilities.ConfirmSelfTest(CapabilityId.Furnishing);
        }
    }

    // Shows a furnishing in one of its states for this player alone, until it is let go with nothing.
    public void Try(Guid id, int? state)
    {
        if (state is { } index)
        {
            tried[id] = index;
        }
        else
        {
            tried.Remove(id);
        }
    }

    public int? StateTriedOn(Guid id) => tried.TryGetValue(id, out var state) ? state : null;

    public void SetVisible(bool shouldBeVisible)
    {
        if (visible == shouldBeVisible)
        {
            return;
        }

        visible = shouldBeVisible;
        foreach (var furnishing in placed.Values)
        {
            Activate(furnishing);
        }
    }

    // A zone's furnishings grow in as its content is let in and shrink away as it is shut out, then stand inactive until let in again.
    private void FollowTheZones()
    {
        if (zonesSeen == SubStages.Changes)
        {
            return;
        }

        zonesSeen = SubStages.Changes;
        foreach (var furnishing in placed.Values.Where(furnishing => furnishing.Item.Zone is not null))
        {
            Place(furnishing);
            Activate(furnishing);
        }
    }

    private bool IsShown(SceneFurnishing item) => visible && SubStages.PresenceOf(item.Zone) > 0f;

    private float PresenceOf(SceneFurnishing item) => presence * SubStages.PresenceOf(item.Zone);

    private void Activate(Placed furnishing)
    {
        var wanted = IsShown(furnishing.Item);
        if (furnishing.Active != wanted)
        {
            furnishing.Active = wanted;
            ((SharedGroupLayoutInstance*)furnishing.Address)->SetActive(wanted);
        }
    }

    public void DestroyAll(string cause)
    {
        transitions.Record($"furnishings — {cause}", LiveCount);
        realised = null;
        refused.Clear();
        tried.Clear();
        if (placed.Count == 0)
        {
            return;
        }

        log.Information("Destroying {Count} furnishings: {Cause}", placed.Count, cause);
        foreach (var (id, existing) in placed.ToArray())
        {
            Destroy(id, existing);
        }

        LoadedCount = 0;
        visible = true;
        covered.Serve([]);
        moving.Play([], Show.Seconds, false, FlashLimit.None);
    }

    // A covered item stands as it is until its picture's files are made and served. Then the covered part is hidden and
    // our copy of it, made with our model, stands where it does and follows it. The item's own objects are never
    // changed. If the files go, the part is shown again. Moving pictures play on our copy.
    private void Cover()
    {
        covered.Serve(placed.Values.Select(furnishing => furnishing.Item.Model).Where(model => model.IsCovered).Distinct());
        var worn = new List<(nint, int)>();
        foreach (var furnishing in placed.Values)
        {
            var ours = covered.ModelOf(furnishing.Item.Model);
            if (furnishing.Worn != 0 && ours?.Ours != furnishing.WornModel)
            {
                TakeOff(furnishing);
            }

            var instance = (SharedGroupLayoutInstance*)furnishing.Address;
            if (ours is null || !SharedGroupFunctions.IsLoaded(instance) || PartOf(instance, ours.Original) is not { } part)
            {
                continue;
            }

            var copy = (BgObject*)furnishing.Worn;
            if (copy == null)
            {
                copy = SceneryFunctions.Create(ours.Ours, Placement.At(Vector3.Zero), 1f);
                if (copy == null)
                {
                    continue;
                }

                (furnishing.Worn, furnishing.WornModel) = ((nint)copy, ours.Ours);
            }

            var original = (BgObject*)part;
            SceneryFunctions.Place(copy, new Placement(original->Position, original->Rotation, original->Scale), 1f);
            SceneryFunctions.SetVisible(copy, IsShown(furnishing.Item));
            SceneryFunctions.SetVisible(original, false);
            worn.Add((furnishing.Worn, ours.Materials));
        }

        moving.Play(worn, Show.Seconds, FlashingGranted(), FlashLimitChosen());
    }

    // The game colours the parts' models, so a dye given before they have loaded would have nothing to land on.
    private static bool PartsHaveLoaded(SharedGroupLayoutInstance* instance)
    {
        foreach (var child in instance->Instances.Instances.AsSpan())
        {
            var layout = child.Value == null ? null : child.Value->Instance;
            var part = layout == null || layout->Id.Type != InstanceType.BgPart ? null : (BgObject*)layout->GetGraphics();
            if (part != null && (part->ModelResourceHandle == null || part->ModelResourceHandle->LoadState != MovingTextures.Loaded))
            {
                return false;
            }
        }

        return true;
    }

    private void Dye(Placed furnishing, SharedGroupLayoutInstance* instance)
    {
        furnishing.DyeShown = furnishing.Item.Dye;
        try
        {
            if (!SharedGroupFunctions.Dye(instance, furnishing.Item.Dye) && !saidADyeWouldNotTake)
            {
                saidADyeWouldNotTake = true;
                log.Warning("The game would not dye {Model} with dye {Dye}", furnishing.Item.Model.SharedGroupPath, furnishing.Item.Dye);
            }
        }
        catch (Exception failure)
        {
            if (!saidADyeWouldNotTake)
            {
                saidADyeWouldNotTake = true;
                log.Error(failure, "Dyeing {Model} with dye {Dye} failed", furnishing.Item.Model.SharedGroupPath, furnishing.Item.Dye);
            }
        }
    }

    private static List<nint> PartsOf(SharedGroupLayoutInstance* instance, nint worn)
    {
        List<nint> parts = [worn];
        foreach (var child in instance->Instances.Instances.AsSpan())
        {
            var layout = child.Value == null ? null : child.Value->Instance;
            if (layout != null && layout->Id.Type == InstanceType.BgPart && layout->GetGraphics() is var graphics && graphics != null)
            {
                parts.Add((nint)graphics);
            }
        }

        return parts;
    }

    private static nint? PartOf(SharedGroupLayoutInstance* instance, string model)
    {
        foreach (var child in instance->Instances.Instances.AsSpan())
        {
            var layout = child.Value == null ? null : child.Value->Instance;
            var part = layout == null || layout->Id.Type != InstanceType.BgPart ? null : (BgObject*)layout->GetGraphics();
            if (part != null && ModelNameOf(part) == model)
            {
                return (nint)part;
            }
        }

        return null;
    }

    // Our copy goes and the item's own part is shown again, if the item is still there to show it.
    private void TakeOff(Placed furnishing)
    {
        if (furnishing.Worn == 0)
        {
            return;
        }

        SceneryFunctions.Destroy((BgObject*)furnishing.Worn);
        var instance = (SharedGroupLayoutInstance*)furnishing.Address;
        if (furnishing.WornModel is { } ours && covered.OriginalOf(ours) is { } model && SharedGroupFunctions.IsLoaded(instance) && PartOf(instance, model) is { } part)
        {
            SceneryFunctions.SetVisible((BgObject*)part, IsShown(furnishing.Item));
        }

        (furnishing.Worn, furnishing.WornModel) = (0, null);
    }

    private static string? ModelNameOf(BgObject* part)
    {
        if (part->ModelResourceHandle == null || part->ModelResourceHandle->LoadState != MovingTextures.Loaded)
        {
            return null;
        }

        ReadOnlySpan<byte> name = part->ModelResourceHandle->FileName;
        return Encoding.ASCII.GetString(name);
    }

    private void Create(SceneFurnishing item)
    {
        if (!item.Model.IsHousingItem)
        {
            return;
        }

        if (!catalogue.Allows(item.Model))
        {
            refused.Add(item.Id);
            KeptOutByTheAllowlist++;
            return;
        }

        var instance = functions.Create(item.Model.SharedGroupPath, ToLayoutTransform(Standing(item), PresenceOf(item)));
        if (instance == null)
        {
            refused.Add(item.Id);
            FailedSpawns++;
            return;
        }

        var made = new Placed((nint)instance, item);
        Activate(made);
        placed[item.Id] = made;
        TotalSpawned++;
    }

    private void Move(Placed existing, SceneFurnishing item)
    {
        var moved = existing with { Item = item };
        Place(moved);
        Activate(moved);
        placed[item.Id] = moved;
    }

    private void Place(Placed furnishing)
    {
        var instance = (SharedGroupLayoutInstance*)furnishing.Address;
        var transform = ToLayoutTransform(Standing(furnishing.Item), PresenceOf(furnishing.Item));
        instance->SetTransformImpl(&transform);
        instance->Instances.ApplyTransforms();
    }

    private HeldState? StateWantedOf(Placed furnishing) =>
        tried.TryGetValue(furnishing.Item.Id, out var state) ? new HeldState(state, Show.NowMs) : furnishing.Item.State;

    // The game is asked only when the state changes. A furnishing nothing holds any longer goes back to the state
    // it starts in, where its model names one. One that names none is made afresh, which is how it first stood.
    private void Switch(Placed furnishing, SharedGroupLayoutInstance* instance, HeldState? wanted)
    {
        furnishing.StateShown = wanted?.Index;
        var states = catalogue.StatesOf(furnishing.Item.Model);
        var toShow = wanted ?? (states.Resting is { } resting ? new HeldState(resting, Show.NowMs) : null);
        if (toShow is not { } state)
        {
            leftToThemselves.Add(furnishing.Item.Id);
            return;
        }

        if (!states.Has(state.Index))
        {
            return;
        }

        try
        {
            var heldForMs = (uint)Math.Clamp(Show.NowMs - state.SinceMs, 0, FurthestIntoAStateMs);
            if (!SharedGroupFunctions.Play(instance, state.Index, heldForMs) && !saidAStateWouldNotPlay)
            {
                saidAStateWouldNotPlay = true;
                log.Warning("The game would not play state {State} of {Model}", state.Index, furnishing.Item.Model.SharedGroupPath);
            }

            if (!saidStatesAreListedOtherwise && !SharedGroupFunctions.Lists(instance, states))
            {
                saidStatesAreListedOtherwise = true;
                log.Warning("The game lists other states for {Model} than its file was read to hold", furnishing.Item.Model.SharedGroupPath);
            }
        }
        catch (Exception failure)
        {
            if (!saidAStateWouldNotPlay)
            {
                saidAStateWouldNotPlay = true;
                log.Error(failure, "Switching {Model} to state {State} failed", furnishing.Item.Model.SharedGroupPath, state.Index);
            }
        }
    }

    private void MakeAfreshThoseLeftToThemselves()
    {
        foreach (var id in leftToThemselves)
        {
            if (placed.TryGetValue(id, out var existing))
            {
                Destroy(id, existing);
                Create(existing.Item);
            }
        }

        leftToThemselves.Clear();
    }

    private Placement Standing(SceneFurnishing item) =>
        item.Motion is { Moves: true } motion ? motion.At(item.Placement, Show.Tempo, Show.Seconds) : item.Placement;

    private void Destroy(Guid id, Placed existing)
    {
        TakeOff(existing);
        functions.Destroy((SharedGroupLayoutInstance*)existing.Address);
        placed.Remove(id);
        TotalDestroyed++;
    }

    private static LayoutTransform ToLayoutTransform(Placement placement, float presence) => new()
    {
        Translation = placement.Position,
        Rotation = placement.Rotation,
        Scale = placement.Scale * MathF.Max(presence, SmallestScale),
    };
}
