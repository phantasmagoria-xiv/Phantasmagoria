using Phantasmagoria.Core.Lantern;

namespace Phantasmagoria.Core.Studio;

// The words for a house the plugin vouched for and what Lantern made of it.
public static class VouchingPhrases
{
    public const int ClaimLifeDays = 45;

    public static string Address(HouseAddress house, string? district) =>
        string.IsNullOrWhiteSpace(district)
            ? $"Ward {house.Ward + 1}, plot {house.Plot + 1}"
            : $"{district}, ward {house.Ward + 1}, plot {house.Plot + 1}";

    public static string Kind(AttestedEstate estate) => estate.Kind switch
    {
        "personal" => "Personal house",
        "free_company" => "Free company house",
        "shared" => "Shared house",
        _ => "House",
    };

    public static string Outcome(AttestedEstate estate) => estate.Outcome switch
    {
        "claimed" => "Yours: you can open a venue here to everyone",
        "renewed" => "Still yours: renewed",
        "taken_over" => "Yours now: passed to you from the last holder",
        "held_by_another" => "Someone else who shares this house already holds the claim",
        "over_the_limit" => "Not added: your account already has the most houses allowed",
        "blocked" => "Not added: an operator has stopped this account claiming this house",
        _ => "Lantern sent a status this version of the plugin doesn't know",
    };
}
