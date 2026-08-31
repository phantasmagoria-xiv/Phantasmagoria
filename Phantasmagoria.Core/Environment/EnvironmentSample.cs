using System.Numerics;

namespace Phantasmagoria.Core.Environment;

public readonly record struct FogLook(Vector4 Color, float Distance, float Thickness, float Opacity);

public readonly record struct AmbientLook(Vector3 Color, float Saturation);

public readonly record struct SunLook(Vector3 SunlightColor, Vector3 MoonlightColor);

public readonly record struct StarLook(
    float ConstellationIntensity,
    float ConstellationCount,
    float StarCount,
    float GalaxyIntensity,
    float StarIntensity,
    Vector4 MoonColor,
    float MoonBrightness);

public readonly record struct CloudLook(
    Vector3 PrimaryColor,
    Vector3 SecondaryColor,
    float ShadowStop,
    float Height,
    uint TextureId,
    uint SideTextureId);

public readonly record struct RainLook(
    float Raindrops,
    float Intensity,
    float Weight,
    float Scatter,
    float Size,
    Vector4 Color);

public readonly record struct ParticleLook(
    float Intensity,
    float Weight,
    float Spread,
    float Speed,
    float Size,
    Vector4 Color,
    float Glow,
    float Spin,
    uint TextureId);

public readonly record struct WindLook(float Direction, float Angle, float Speed);

public readonly record struct EnvironmentSample(
    FogLook Fog,
    AmbientLook Ambient,
    uint SkyTextureId,
    SunLook Sun = default,
    StarLook Stars = default,
    CloudLook Clouds = default,
    RainLook Rain = default,
    ParticleLook Particles = default,
    WindLook Wind = default,
    GradeLook Grade = default);
