namespace Phantasmagoria.Core.Stages;

// How much a Projection Anchor's stage may hold follows its size, so a small stage can't hold a large stage's worth.
public readonly record struct AnchorBudget(int Furnishings, int Lights, int Effects, int Zones)
{
    public static AnchorBudget For(AnchorSize size) => size switch
    {
        AnchorSize.Small => new(128, 16, 32, 4),
        AnchorSize.Medium => new(256, 32, 64, 8),
        _ => new(512, 64, 128, 16),
    };

    public bool Admits(int furnishings, int lights, int effects, int zones) =>
        furnishings <= Furnishings && lights <= Lights && effects <= Effects && zones <= Zones;

    // Which limit is passed, in words for the host. Null when everything fits.
    public string? WhyNotAdmitted(int furnishings, int lights, int effects, int zones) =>
        furnishings > Furnishings ? Over(furnishings, Furnishings, "furnishings")
        : lights > Lights ? Over(lights, Lights, "lights")
        : effects > Effects ? Over(effects, Effects, "effects")
        : zones > Zones ? Over(zones, Zones, "zones")
        : null;

    private static string Over(int held, int most, string kind) => $"This anchor's stage holds at most {most} {kind}, and the scene has {held}.";
}
