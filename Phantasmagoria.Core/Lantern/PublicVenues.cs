using System.Collections.Immutable;
using System.Text.Json;
using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Core.Lantern;

// The venues open to everyone, as Lantern lists them: the first letters of the hash each house and its ward would have on the list's day.
// A place is checked against it here, so Lantern hears of a place only when a public venue stands there.
public sealed record PublicVenueList(long Day, ImmutableHashSet<string> Fingerprints, string? Version)
{
    public const int FingerprintLength = 16;
    private const int MostFingerprints = 200_000;

    public static readonly PublicVenueList Empty = new(0, [], null);

    public bool Lists(StageLocation location) => Discovery.KeyFor(location) is { } key && Lists(key);

    public bool Lists(string key) => !Fingerprints.IsEmpty && Fingerprints.Contains(Discovery.Hash(key, Day)[..FingerprintLength]);

    public static PublicVenueList? Parse(string written, string? version)
    {
        try
        {
            using var document = JsonDocument.Parse(written);
            var list = document.RootElement;
            if (list.ValueKind != JsonValueKind.Object
                || !list.TryGetProperty("day", out var day) || day.ValueKind != JsonValueKind.Number || !day.TryGetInt64(out var onDay) || onDay < 0
                || !list.TryGetProperty("fingerprints", out var listed) || listed.ValueKind != JsonValueKind.Array
                || listed.GetArrayLength() > MostFingerprints)
            {
                return null;
            }

            var fingerprints = listed.EnumerateArray()
                .Select(entry => entry.ValueKind == JsonValueKind.String ? entry.GetString() : null)
                .OfType<string>()
                .Where(IsAFingerprint)
                .Select(fingerprint => fingerprint[..FingerprintLength])
                .ToImmutableHashSet(StringComparer.Ordinal);
            return new PublicVenueList(onDay, fingerprints, version);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsAFingerprint(string entry) =>
        entry.Length >= FingerprintLength && entry.All(letter => letter is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
}

// The list last fetched and when it is worth asking again.
public sealed class PublicVenueCache(Func<DateTimeOffset> now)
{
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(10);

    private DateTimeOffset? askedAt;

    public PublicVenueList List { get; private set; } = PublicVenueList.Empty;

    public bool IsDue => askedAt is not { } asked || now() - asked >= RefreshEvery;

    public string? HeldVersion => List.Version;

    public bool Lists(StageLocation location) => List.Lists(location);

    // Lantern answers with nothing when the list held is still the current one.
    public void Keep(PublicVenueList? fresh)
    {
        askedAt = now();
        List = fresh ?? List;
    }

    public void AskedInVain() => askedAt = now();

    // Asked again at the next chance, keeping the list held until the answer comes.
    public void AskAgainSoon() => askedAt = null;

    public void Forget() => (List, askedAt) = (PublicVenueList.Empty, null);
}
