using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Environment;

namespace Phantasmagoria.Core.Studio;

// What a cue's tracks, values and easings are called where a host reads them.
public static class CueTargetNames
{
    public const string HouseLights = "House lights";
    private const string GoneZone = "A zone no longer here";
    private const string GoneEffect = "An effect no longer here";

    // The channels of the environment as the inspector groups them.
    public static readonly IReadOnlyList<(string Group, IReadOnlyList<EnvironmentChannel> Channels)> EnvironmentGroups =
    [
        ("Fog", [EnvironmentChannel.FogColor, EnvironmentChannel.FogDistance, EnvironmentChannel.FogThickness, EnvironmentChannel.FogOpacity]),
        ("Ambient light", [EnvironmentChannel.AmbientColor, EnvironmentChannel.AmbientSaturation]),
        ("Sky", [EnvironmentChannel.SkyTexture]),
        ("Sun and moon light", [EnvironmentChannel.Sunlight, EnvironmentChannel.Moonlight]),
        ("Stars and moon",
        [
            EnvironmentChannel.StarCount, EnvironmentChannel.StarIntensity, EnvironmentChannel.ConstellationIntensity,
            EnvironmentChannel.ConstellationCount, EnvironmentChannel.GalaxyIntensity, EnvironmentChannel.MoonColor, EnvironmentChannel.MoonBrightness,
        ]),
        ("Clouds",
        [
            EnvironmentChannel.CloudPrimaryColor, EnvironmentChannel.CloudSecondaryColor, EnvironmentChannel.CloudShadowStop,
            EnvironmentChannel.CloudHeight, EnvironmentChannel.CloudTexture, EnvironmentChannel.CloudSideTexture,
        ]),
        ("Rain",
        [
            EnvironmentChannel.Raindrops, EnvironmentChannel.RainIntensity, EnvironmentChannel.RainWeight,
            EnvironmentChannel.RainScatter, EnvironmentChannel.RainSize, EnvironmentChannel.RainColor,
        ]),
        ("Particles",
        [
            EnvironmentChannel.ParticleTexture, EnvironmentChannel.ParticleIntensity, EnvironmentChannel.ParticleWeight,
            EnvironmentChannel.ParticleSpread, EnvironmentChannel.ParticleSpeed, EnvironmentChannel.ParticleSize,
            EnvironmentChannel.ParticleColor, EnvironmentChannel.ParticleGlow, EnvironmentChannel.ParticleSpin,
        ]),
        ("Wind", [EnvironmentChannel.WindDirection, EnvironmentChannel.WindAngle, EnvironmentChannel.WindSpeed]),
        ("Colour grade",
        [
            EnvironmentChannel.GradeSaturation, EnvironmentChannel.GradeBrightness, EnvironmentChannel.GradeContrast,
            EnvironmentChannel.GradeTint, EnvironmentChannel.GradeTintStrength, EnvironmentChannel.GradeSepia,
            EnvironmentChannel.GradeMonochrome, EnvironmentChannel.GradeHue, EnvironmentChannel.GradeCrush, EnvironmentChannel.GradeGain,
        ]),
        ("Time and weather", [EnvironmentChannel.DayTime, EnvironmentChannel.Weather]),
    ];

    public static string Of(EnvironmentChannel channel) => channel switch
    {
        EnvironmentChannel.FogColor => "Fog colour",
        EnvironmentChannel.FogDistance => "Fog distance",
        EnvironmentChannel.FogThickness => "Fog thickness",
        EnvironmentChannel.FogOpacity => "Fog opacity",
        EnvironmentChannel.AmbientColor => "Ambient colour",
        EnvironmentChannel.AmbientSaturation => "Ambient saturation",
        EnvironmentChannel.SkyTexture => "Sky",
        EnvironmentChannel.DayTime => "Time of day",
        EnvironmentChannel.Weather => "Weather",
        EnvironmentChannel.Sunlight => "Sunlight",
        EnvironmentChannel.Moonlight => "Moonlight",
        EnvironmentChannel.ConstellationIntensity => "Constellations",
        EnvironmentChannel.ConstellationCount => "Constellation count",
        EnvironmentChannel.StarCount => "Star count",
        EnvironmentChannel.GalaxyIntensity => "Galaxy",
        EnvironmentChannel.StarIntensity => "Star intensity",
        EnvironmentChannel.MoonColor => "Moon colour",
        EnvironmentChannel.MoonBrightness => "Moon brightness",
        EnvironmentChannel.CloudPrimaryColor => "Cloud colour",
        EnvironmentChannel.CloudSecondaryColor => "Cloud shade colour",
        EnvironmentChannel.CloudShadowStop => "Cloud shadow",
        EnvironmentChannel.CloudHeight => "Cloud height",
        EnvironmentChannel.CloudTexture => "Cloud texture",
        EnvironmentChannel.CloudSideTexture => "Horizon cloud texture",
        EnvironmentChannel.Raindrops => "Raindrops",
        EnvironmentChannel.RainIntensity => "Rain intensity",
        EnvironmentChannel.RainWeight => "Rain weight",
        EnvironmentChannel.RainScatter => "Rain scatter",
        EnvironmentChannel.RainSize => "Rain size",
        EnvironmentChannel.RainColor => "Rain colour",
        EnvironmentChannel.ParticleIntensity => "Particle intensity",
        EnvironmentChannel.ParticleWeight => "Particle weight",
        EnvironmentChannel.ParticleSpread => "Particle spread",
        EnvironmentChannel.ParticleSpeed => "Particle speed",
        EnvironmentChannel.ParticleSize => "Particle size",
        EnvironmentChannel.ParticleColor => "Particle colour",
        EnvironmentChannel.ParticleGlow => "Particle glow",
        EnvironmentChannel.ParticleSpin => "Particle spin",
        EnvironmentChannel.ParticleTexture => "Particle texture",
        EnvironmentChannel.WindDirection => "Wind direction",
        EnvironmentChannel.WindAngle => "Wind angle",
        EnvironmentChannel.WindSpeed => "Wind speed",
        EnvironmentChannel.GradeHue => "Grade hue",
        EnvironmentChannel.GradeSaturation => "Grade saturation",
        EnvironmentChannel.GradeBrightness => "Grade brightness",
        EnvironmentChannel.GradeContrast => "Grade contrast",
        EnvironmentChannel.GradeTint => "Grade tint",
        EnvironmentChannel.GradeTintStrength => "Grade tint strength",
        EnvironmentChannel.GradeSepia => "Grade sepia",
        EnvironmentChannel.GradeMonochrome => "Grade monochrome",
        EnvironmentChannel.GradeCrush => "Grade crushed blacks",
        EnvironmentChannel.GradeGain => "Grade lifted whites",
        _ => "Unknown channel",
    };

    // An item is named by whoever knows the stage. One that is no longer on it gives nothing.
    public static string Of(CueTarget target, Func<Guid, string?> labelOfItem) => target.Kind switch
    {
        CueTargetKind.Environment => Of(target.Channel),
        CueTargetKind.LightIntensity => $"{labelOfItem(target.Item) ?? "A light no longer here"} · intensity",
        CueTargetKind.LightColour => $"{labelOfItem(target.Item) ?? "A light no longer here"} · colour",
        CueTargetKind.ItemShown => $"{labelOfItem(target.Item) ?? "An item no longer here"} · shown",
        CueTargetKind.GroupShown => $"Group {target.Group} · shown",
        CueTargetKind.HouseLights => HouseLights,
        CueTargetKind.FurnishingState => $"{labelOfItem(target.Item) ?? "A furnishing no longer here"} · state",
        CueTargetKind.ZoneEnvironment => $"{labelOfItem(target.Item) ?? GoneZone} · {Of(target.Channel).ToLowerInvariant()}",
        CueTargetKind.ZoneStrength => $"{labelOfItem(target.Item) ?? GoneZone} · strength",
        CueTargetKind.ZoneCentre => $"{labelOfItem(target.Item) ?? GoneZone} · place",
        CueTargetKind.ZoneExtent => $"{labelOfItem(target.Item) ?? GoneZone} · size",
        CueTargetKind.EffectTint => $"{labelOfItem(target.Item) ?? GoneEffect} · tint",
        CueTargetKind.EffectFire => $"{labelOfItem(target.Item) ?? GoneEffect} · fire",
        _ => "Unknown track",
    };

    // The span a number's slider and curve run over, where the number has one.
    public static (float Low, float High)? RangeOf(CueTarget target) => target switch
    {
        { Kind: CueTargetKind.LightIntensity } => (0f, CueLimits.BrightestLight),
        { Kind: CueTargetKind.HouseLights or CueTargetKind.ZoneStrength } => (0f, 1f),
        { Kind: CueTargetKind.Environment or CueTargetKind.ZoneEnvironment, Channel: EnvironmentChannel.DayTime } => (0f, TimeOfDay.SecondsPerDay),
        { Kind: CueTargetKind.Environment or CueTargetKind.ZoneEnvironment, Channel: EnvironmentChannel.FogOpacity } => (0f, 1f),
        { Kind: CueTargetKind.Environment or CueTargetKind.ZoneEnvironment, Channel: EnvironmentChannel.WindDirection } => (-MathF.PI, MathF.PI),
        _ => null,
    };

    public static string Of(Easing easing) => easing switch
    {
        Easing.EaseIn => "Ease in: slow, then fast",
        Easing.EaseOut => "Ease out: fast, then slow",
        Easing.EaseInOut => "Ease in and out",
        Easing.Step => "Step: jump at the keyframe",
        _ => "Linear",
    };

    public static string Describe(CueTarget target, CueValue value) => target.ValueKind switch
    {
        _ when target.Kind == CueTargetKind.EffectFire => "fire",
        _ when target.Kind == CueTargetKind.EffectTint => $"{TintOf(value)} at {value.Amount.W * 100f:0}% opacity",
        CueValueKind.Shown => value.IsShown ? "shown" : "hidden",
        CueValueKind.Choice => $"number {value.Choice}",
        CueValueKind.State => $"State {value.AsState + 1}",
        CueValueKind.Colour => $"#{Byte(value.Amount.X):x2}{Byte(value.Amount.Y):x2}{Byte(value.Amount.Z):x2}",
        CueValueKind.Point => $"{value.Amount.X:0.##}, {value.Amount.Y:0.##}, {value.Amount.Z:0.##}",
        _ when target.Channel == EnvironmentChannel.DayTime => StageTitle.ClockOf(value.AsNumber),
        _ when target.Kind is CueTargetKind.HouseLights or CueTargetKind.ZoneStrength => $"{value.AsNumber * 100f:0}%",
        _ => $"{value.AsNumber:0.##}",
    };

    // A tint above 1 brightens, so it is given as numbers rather than as a colour that cannot show it.
    private static string TintOf(CueValue value) => value.Amount.X > 1f || value.Amount.Y > 1f || value.Amount.Z > 1f
        ? $"{value.Amount.X:0.##}, {value.Amount.Y:0.##}, {value.Amount.Z:0.##}"
        : $"#{Byte(value.Amount.X):x2}{Byte(value.Amount.Y):x2}{Byte(value.Amount.Z):x2}";

    public static string Clock(double ms) => ms < 60_000d ? $"{ms / 1000d:0.00} s" : $"{(int)(ms / 60_000d)}:{ms % 60_000d / 1000d:00.0}";

    private static int Byte(float part) => (int)MathF.Round(Math.Clamp(part, 0f, 1f) * 255f);
}
