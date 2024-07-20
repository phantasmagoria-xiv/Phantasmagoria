// Layout ported from Brio (GPL-3.0, https://github.com/Etheirys/Brio), which derived it from Ktisis.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Phantasmagoria.Interop.Atmosphere;

[StructLayout(LayoutKind.Explicit, Size = 0x2F8)]
internal struct EnvState
{
    [FieldOffset(0x008)] public uint SkyTextureId;
    [FieldOffset(0x020)] public EnvLighting Lighting;
    [FieldOffset(0x098)] public EnvStars Stars;
    [FieldOffset(0x0C0)] public EnvFog Fog;
    [FieldOffset(0x148)] public EnvClouds Clouds;
    [FieldOffset(0x170)] public EnvRain Rain;
    [FieldOffset(0x1A4)] public EnvParticles Particles;
    [FieldOffset(0x1D8)] public EnvWind Wind;
}

[StructLayout(LayoutKind.Explicit, Size = 0x40)]
internal struct EnvLighting
{
    [FieldOffset(0x00)] public Vector3 SunlightColor;
    [FieldOffset(0x0C)] public Vector3 MoonlightColor;
    [FieldOffset(0x18)] public Vector3 AmbientColor;
    [FieldOffset(0x28)] public float AmbientSaturation;
    [FieldOffset(0x2C)] public float AmbientTemperature;
    [FieldOffset(0x34)] public float LightDistance;
}

[StructLayout(LayoutKind.Explicit, Size = 0x28)]
internal struct EnvStars
{
    [FieldOffset(0x00)] public float ConstellationIntensity;
    [FieldOffset(0x04)] public float ConstellationCount;
    [FieldOffset(0x08)] public float StarCount;
    [FieldOffset(0x0C)] public float GalaxyIntensity;
    [FieldOffset(0x10)] public float StarIntensity;
    [FieldOffset(0x14)] public Vector4 MoonColor;
    [FieldOffset(0x24)] public float MoonBrightness;
}

[StructLayout(LayoutKind.Explicit, Size = 0x28)]
internal struct EnvFog
{
    [FieldOffset(0x00)] public Vector4 Color;
    [FieldOffset(0x10)] public float Distance;
    [FieldOffset(0x14)] public float Thickness;
    [FieldOffset(0x18)] public float SkySmoothness;
    [FieldOffset(0x1C)] public float SkyOpacity;
    [FieldOffset(0x20)] public float FogOpacity;
    [FieldOffset(0x24)] public float SunVisibility;
}

[StructLayout(LayoutKind.Explicit, Size = 0x28)]
internal struct EnvClouds
{
    [FieldOffset(0x00)] public Vector3 PrimaryColor;
    [FieldOffset(0x0C)] public Vector3 SecondaryColor;
    [FieldOffset(0x18)] public float ShadowStop;
    [FieldOffset(0x1C)] public float Height;
    [FieldOffset(0x20)] public uint TextureId;
    [FieldOffset(0x24)] public uint SideTextureId;
}

[StructLayout(LayoutKind.Explicit, Size = 0x34)]
internal struct EnvRain
{
    [FieldOffset(0x00)] public float Raindrops;
    [FieldOffset(0x04)] public float Intensity;
    [FieldOffset(0x08)] public float Weight;
    [FieldOffset(0x0C)] public float Scatter;
    [FieldOffset(0x14)] public float Size;
    [FieldOffset(0x18)] public Vector4 Color;
}

[StructLayout(LayoutKind.Explicit, Size = 0x34)]
internal struct EnvParticles
{
    [FieldOffset(0x04)] public float Intensity;
    [FieldOffset(0x08)] public float Weight;
    [FieldOffset(0x0C)] public float Spread;
    [FieldOffset(0x10)] public float Speed;
    [FieldOffset(0x14)] public float Size;
    [FieldOffset(0x18)] public Vector4 Color;
    [FieldOffset(0x28)] public float Glow;
    [FieldOffset(0x2C)] public float Spin;
    [FieldOffset(0x30)] public uint TextureId;
}

[StructLayout(LayoutKind.Explicit, Size = 0x0C)]
internal struct EnvWind
{
    [FieldOffset(0x00)] public float Direction;
    [FieldOffset(0x04)] public float Angle;
    [FieldOffset(0x08)] public float Speed;
}
