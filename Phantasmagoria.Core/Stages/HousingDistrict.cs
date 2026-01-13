namespace Phantasmagoria.Core.Stages;

// Housing zones are named by district: "r1h1" is Empyreum's ward zone and "r1i1", "r1i2"… are its house interiors.
public static class HousingDistrict
{
    private const int DistrictPrefixLength = 2;
    private const char InteriorMarker = 'i';

    public static string? WardZoneOf(string interiorZoneName) =>
        interiorZoneName.Length > DistrictPrefixLength && interiorZoneName[DistrictPrefixLength] == InteriorMarker
            ? $"{interiorZoneName[..DistrictPrefixLength]}h1"
            : null;
}
