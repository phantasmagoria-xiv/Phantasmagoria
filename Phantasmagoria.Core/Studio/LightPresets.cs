using System.Numerics;
using Phantasmagoria.Core.Lights;

namespace Phantasmagoria.Core.Studio;

public sealed record LightPreset(string Name, LightShape Shape, LightLook Look);

public static class LightPresets
{
    public static readonly IReadOnlyList<LightPreset> All =
    [
        new("Warm candle", LightShape.Point, LightLook.WarmCandle),
        new("Hearth glow", LightShape.Point, LightLook.WarmCandle with { Color = new Vector3(1f, 0.45f, 0.18f), Intensity = 10f, Range = 9f }),
        new("Moonbeam", LightShape.Spot, LightLook.WarmCandle with { Color = new Vector3(0.62f, 0.74f, 1f), Intensity = 8f, Range = 12f, ConeAngleDegrees = 30f }),
        new("Stage white", LightShape.Spot, LightLook.WarmCandle with { Color = new Vector3(1f, 0.97f, 0.9f), Intensity = 14f, Range = 14f, ConeAngleDegrees = 35f }),
        new("Violet wash", LightShape.Point, LightLook.WarmCandle with { Color = new Vector3(0.7f, 0.5f, 1f), Intensity = 7f, Range = 10f }),
        new("Rose wash", LightShape.Point, LightLook.WarmCandle with { Color = new Vector3(1f, 0.45f, 0.6f), Intensity = 7f, Range = 10f }),
        new("Sea green", LightShape.Point, LightLook.WarmCandle with { Color = new Vector3(0.35f, 0.9f, 0.7f), Intensity = 7f, Range = 10f }),
        new("Ember", LightShape.Point, LightLook.WarmCandle with { Color = new Vector3(1f, 0.25f, 0.1f), Intensity = 4f, Range = 4f }),
    ];
}
