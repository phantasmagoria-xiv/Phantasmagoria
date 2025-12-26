using System.Security.Cryptography;
using System.Text;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Core.Lantern;

// What the plugin tells Lantern about where it is: a daily hash of the house it is inside or the ward it is walking through, and nothing anywhere else.
public static class Discovery
{
    private const string HashDomain = "phantasmagoria-stage";

    public static string? KeyFor(StageLocation location) => location.Kind switch
    {
        StageKind.Interior => StageKey.HouseOf(location),
        StageKind.Yard or StageKind.Ward => StageKey.WardOf(location),
        _ => null,
    };

    public static long DayOf(DateTimeOffset moment) => moment.ToUnixTimeSeconds() / 86_400;

    public static string Hash(string key, long day) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{HashDomain}|{key}|{day}")));
}
