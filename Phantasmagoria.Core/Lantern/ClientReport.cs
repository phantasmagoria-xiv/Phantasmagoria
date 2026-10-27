using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Consent;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Lantern;

// What this computer could show of a venue's stage and why the rest was left out, as counts. It names no character,
// no item and no account: Lantern files it under a name it makes from the device and the venue together.
public sealed record ClientReport(
    string Stage,
    string PluginVersion,
    string GameVersion,
    bool Joined,
    IReadOnlyDictionary<string, string> Capabilities,
    IReadOnlyDictionary<string, int> Skipped)
{
    public static ClientReport Of(
        string stage,
        string pluginVersion,
        string gameVersion,
        bool joined,
        Scene whole,
        Grants grants,
        IEnumerable<CapabilityStatus> capabilities,
        SkippedByLimits skipped,
        int skippedForDistance)
    {
        var statuses = capabilities.ToDictionary(status => status.Id);
        var reasons = joined ? WhyNotShown(whole, grants, statuses, skipped, skippedForDistance) : new Dictionary<string, int> { ["not_joined"] = 1 };
        return new ClientReport(
            stage,
            pluginVersion,
            gameVersion,
            joined,
            statuses.Values.ToDictionary(status => WireName(status.Id), status => WireState(status.State)),
            reasons);
    }

    private static Dictionary<string, int> WhyNotShown(
        Scene whole,
        Grants grants,
        Dictionary<CapabilityId, CapabilityStatus> statuses,
        SkippedByLimits skipped,
        int skippedForDistance)
    {
        var reasons = new Dictionary<string, int>();
        void Count(string reason, int items)
        {
            if (items > 0)
            {
                reasons[reason] = reasons.GetValueOrDefault(reason) + items;
            }
        }

        bool Works(CapabilityId id) => statuses.TryGetValue(id, out var status) && status.IsUsable;

        foreach (var kind in Grants.Kinds.Where(kind => kind != SceneKind.Flashing && Grants.Uses(whole, kind)))
        {
            var items = ItemsOf(whole, kind);
            if (!grants.Allows(kind))
            {
                Count(ConsentReason(kind), items);
            }
            else if (!Works(CapabilityOf(kind)))
            {
                Count("capability_broken", items);
            }
        }

        if (!grants.Flashing && grants.Lights)
        {
            Count("flashing_not_granted", whole.Lights.Count(light => light.Animation.Flashes));
        }

        var limited = skipped.Furnishings + skipped.Lights + skipped.Effects;
        var forDistance = Math.Clamp(skippedForDistance, 0, limited);
        Count("limit_distance", forDistance);
        Count("limit_count", limited - forDistance);
        return reasons;
    }

    private static int ItemsOf(Scene scene, SceneKind kind) => kind switch
    {
        SceneKind.Furnishings => scene.Furnishings.Count,
        SceneKind.Lights => scene.Lights.Count,
        SceneKind.Pictures => scene.Lights.Count(light => light.Picture is not null) + scene.Furnishings.Count(item => item.Model.Picture is not null),
        SceneKind.Models => scene.Furnishings.Count(item => item.Model.IsMade),
        SceneKind.Text => scene.Furnishings.Count(item => item.Model.IsText),
        SceneKind.Blocking => scene.Furnishings.Count(item => item.Collides),
        SceneKind.Effects => scene.Effects.Count,
        _ => 1,
    };

    private static string ConsentReason(SceneKind kind) => kind switch
    {
        SceneKind.Environment => "consent_environment",
        SceneKind.TimeAndWeather => "consent_time_weather",
        SceneKind.Furnishings => "consent_furnishings",
        SceneKind.Lights => "consent_lights",
        SceneKind.Blocking => "consent_blocking",
        SceneKind.Pictures => "consent_pictures",
        SceneKind.Models => "consent_models",
        SceneKind.Text => "consent_text",
        _ => "consent_effects",
    };

    private static CapabilityId CapabilityOf(SceneKind kind) => kind switch
    {
        SceneKind.Environment => CapabilityId.EnvironmentOverride,
        SceneKind.TimeAndWeather => CapabilityId.TimeAndWeather,
        SceneKind.Furnishings => CapabilityId.Furnishing,
        SceneKind.Lights or SceneKind.Pictures => CapabilityId.Light,
        SceneKind.Blocking or SceneKind.Models or SceneKind.Text => CapabilityId.Furnishing,
        _ => CapabilityId.Effect,
    };

    public static string WireName(CapabilityId id) => id switch
    {
        CapabilityId.EnvironmentOverride => "environment_override",
        CapabilityId.TimeAndWeather => "time_and_weather",
        CapabilityId.Furnishing => "furnishing",
        CapabilityId.Light => "light",
        CapabilityId.Effect => "effect",
        CapabilityId.FreeStandingCharacterEffect => "free_standing_character_effect",
        CapabilityId.ColourGrade => "colour_grade",
        CapabilityId.WeatherEffects => "weather_effects",
        _ => id.ToString().ToLowerInvariant(),
    };

    public static string WireState(CapabilityState state) => state switch
    {
        CapabilityState.Available => "available",
        CapabilityState.AwaitingSelfTest => "awaiting_self_test",
        CapabilityState.SignatureMissing => "missing",
        CapabilityState.Faulted => "faulted",
        _ => "unresolved",
    };
}

// A report is sent a little after arriving at a stage, then once a minute while the player stays.
public sealed class ReportCadence(TimeSpan every, TimeSpan settle)
{
    public static ReportCadence EveryMinute() => new(TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(10));

    private string? place;
    private DateTimeOffset arrivedAt;
    private DateTimeOffset? sentAt;

    public bool IsDue(string? where, DateTimeOffset now)
    {
        if (where != place)
        {
            (place, arrivedAt, sentAt) = (where, now, null);
        }

        if (where is null)
        {
            return false;
        }

        return sentAt is { } sent ? now - sent >= every : now - arrivedAt >= settle;
    }

    public void Sent(DateTimeOffset now) => sentAt = now;
}
