using System.Globalization;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Core.Studio;

public enum StandingTone
{
    Good,
    Muted,
    Caution,
    Bad,
}

// Who sees a stage, in a word or two for its pill, and why when there is more to say.
public sealed record StageStanding(string Text, StandingTone Tone, string? Why = null);

public static class StagePhrases
{
    public const int LongestName = 64;
    public const int LongestListing = 600;

    public static StageStanding Standing(StageEntry entry)
    {
        if (entry.Anchor is { } anchor)
        {
            return Standing(anchor);
        }

        var house = entry.House!;
        return house switch
        {
            { HeldPrivate: true } => new("Held back", StandingTone.Bad, "An operator made it private."),
            { Public: true } => new("Public", StandingTone.Good, "Everyone with the plugin is asked to join."),
            _ => new("Private", StandingTone.Muted, WhoSees(entry)),
        };
    }

    private static StageStanding Standing(AnchorView anchor)
    {
        if (anchor.Lapsed)
        {
            return new("Lapsed", StandingTone.Caution, "Hidden until renewed.");
        }

        if (!anchor.IsPublic)
        {
            return new("Private", StandingTone.Muted, anchor.Personal ? "You and your pairs." : $"Only {anchor.TroupeName}.");
        }

        return anchor.Review switch
        {
            "held" => new("Held back", StandingTone.Bad, anchor.ReviewNote is { Length: > 0 } note ? $"An operator held it back: {note}" : "An operator held it back."),
            "removed" => new("Taken down", StandingTone.Bad, "An operator took it down."),
            _ => new("Public", StandingTone.Good, "Everyone with the plugin is asked to join."),
        };
    }

    public static string WhoSees(StageEntry entry) => entry.IsPersonal ? "You and your pairs." : $"Only {entry.Group.Name}.";

    // Where a stage is: the world, the place, and a house's ward and plot, or the ward an anchor on a housing street stands in.
    public static string Where(StageEntry entry, string? world, string? place)
    {
        var spot = entry.House is { House: var house }
            ? VouchingPhrases.Address(house, place)
            : entry.Anchor is { } anchor && YourStages.IsAHousingDistrict(anchor.TerritoryType) && anchor.Instance > 0
                ? string.IsNullOrWhiteSpace(place) ? $"Ward {anchor.Instance}" : $"{place}, ward {anchor.Instance}"
                : string.IsNullOrWhiteSpace(place) ? "Somewhere unknown" : place;
        return string.IsNullOrWhiteSpace(world) ? spot : $"{world} · {spot}";
    }

    // Null for an anchor that never lapses.
    public static string? Lapse(AnchorView anchor, DateTimeOffset now)
    {
        if (anchor.ExpiresAtMs is not { } expires)
        {
            return null;
        }

        var at = DateTimeOffset.FromUnixTimeMilliseconds(expires);
        if (anchor.Lapsed || at <= now)
        {
            return "Lapsed. Renew to show it again.";
        }

        var days = (int)Math.Floor((at - now).TotalDays);
        var when = days switch
        {
            0 => "today",
            1 => "tomorrow",
            _ => $"in {days} days",
        };
        return $"Lapses {when} ({at.ToString("d MMMM", CultureInfo.InvariantCulture)})";
    }

    public static string? WhyNotName(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0)
        {
            return "Give it a name first.";
        }

        if (trimmed.Length > LongestName || trimmed.Any(char.IsControl))
        {
            return $"At most {LongestName} letters.";
        }

        return null;
    }

    public static string? WhyNotListing(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length > LongestListing || trimmed.Any(letter => char.IsControl(letter) && letter != '\n')
            ? $"At most {LongestListing} letters."
            : null;
    }

    // Who holds the claim on a house, which only they can open to everyone.
    public static string Claim(ListedVenue house) => house.Claim switch
    {
        ListedVenue.YourClaim => "Yours: you can make it public.",
        ListedVenue.AHostsClaim => house.ClaimHolder is { Length: > 0 } holder ? $"{holder} holds it: only they can make it public." : "A host holds it: only they can make it public.",
        ListedVenue.NoClaim => "Nobody: log in as the owner, with Send my house list on.",
        _ => "Someone else who shares the house holds it.",
    };

    public static string Describe(AnchorFootprint footprint) => footprint.Shape switch
    {
        AnchorShape.Circle => $"{Capital(AnchorView.NameOf(footprint.Size))} circle, {footprint.Half.X * 2f:0} yalms",
        _ => $"{Capital(AnchorView.NameOf(footprint.Size))} {AnchorView.NameOf(footprint.Shape)}, {footprint.Half.X * 2f:0.#} × {footprint.Half.Y * 2f:0.#} yalms",
    };

    private static string Capital(string word) => word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..];

    public static string Holds(AnchorSize size)
    {
        var budget = AnchorBudget.For(size);
        return $"Holds {budget.Furnishings} furnishings, {budget.Lights} lights, {budget.Effects} effects and {budget.Zones} zones.";
    }

    // Largest first, as the slots are offered. A public anchor takes one of the group's and one of the player's own, so
    // the fewer of the two is what's left.
    public static string SlotsLeft(AnchorSlotUse slots)
    {
        string Left(Func<AnchorSize, int> free) => string.Join(", ", Enum.GetValues<AnchorSize>().Reverse().Select(size => $"{free(size)} {AnchorView.NameOf(size)}"));
        var publicLeft = Left(size => Math.Min(slots.PublicGroup.Of(size).Free, slots.PublicYours.Of(size).Free));
        var privateLeft = Left(size => slots.GroupOnly.Of(size).Free);
        return $"Public: {publicLeft}. Private: {privateLeft}.";
    }
}
