using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Stages;

// How much the stage being built may hold, in the words the Studio uses when it is full: any scene as much as a scene may,
// an open-world stage as much as its anchor's size allows.
public sealed record StageRoom(AnchorBudget Budget, string Holder)
{
    public static readonly StageRoom OfAScene = new(new AnchorBudget(SceneBudget.Furnishings, SceneBudget.Lights, SceneBudget.Effects, SceneBudget.Zones), "a scene");

    public static StageRoom Of(SiteAnchor? site) => site is null ? OfAScene : new(site.Budget, $"a {AnchorView(site.Footprint.Size)} anchor's stage");

    public int Furnishings => Budget.Furnishings;

    public int Lights => Budget.Lights;

    public int Effects => Budget.Effects;

    public int Zones => Budget.Zones;

    public string NoRoomForFurnishings => $"Not added: {Holder} holds at most {Furnishings} furnishings, counting text, pictures, models and scenery.";

    public string NoRoomFor(string kind) => $"Not added: {Holder} holds at most {MostOf(kind)} {kind}.";

    // Why nothing more of these kinds can be picked up to place, when the stage is already too full to take them.
    public string? WhyNoRoomFor(Scene scene, int furnishings = 0, int lights = 0, int effects = 0) =>
        furnishings > 0 && scene.Furnishings.Count + furnishings > Furnishings ? Full("furnishings", Furnishings, scene.Furnishings.Count)
        : lights > 0 && scene.Lights.Count + lights > Lights ? Full("lights", Lights, scene.Lights.Count)
        : effects > 0 && scene.Effects.Count + effects > Effects ? Full("effects", Effects, scene.Effects.Count)
        : null;

    public string? WhyNoRoomForAZone(Scene scene) =>
        scene.Zones.Count >= Zones ? $"{char.ToUpperInvariant(Holder[0])}{Holder[1..]} holds at most {Zones} zones, and this one has {scene.Zones.Count}." : null;

    private int MostOf(string kind) => kind switch
    {
        "lights" => Lights,
        "effects" => Effects,
        "zones" => Zones,
        _ => Furnishings,
    };

    private string Full(string kind, int most, int held) => $"Not picked up: {Holder} holds at most {most} {kind}, and this one has {held}.";

    private static string AnchorView(AnchorSize size) => size.ToString().ToLowerInvariant();
}
