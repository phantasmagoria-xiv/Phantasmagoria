using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Phantasmagoria.Interop.Atmosphere;

[StructLayout(LayoutKind.Explicit, Size = 0x2F8)]
internal struct EnvironmentLayout
{
    [FieldOffset(0x08)] public uint SkyTextureId;
    [FieldOffset(0x20)] public Vector3 SunlightColor;
    [FieldOffset(0x2C)] public Vector3 MoonlightColor;
    [FieldOffset(0x4C)] public float AmbientSaturation;
    [FieldOffset(0x74)] public AmbientColors AmbientColors;
    [FieldOffset(0x98)] public StarBlock Stars;
    [FieldOffset(0xC0)] public FogBlock Fog;
    [FieldOffset(0x148)] public CloudBlock Clouds;
    [FieldOffset(0x174)] public RainBlock Rain;
    [FieldOffset(0x1A8)] public ParticleBlock Particles;
    [FieldOffset(0x1D8)] public WindBlock Wind;
}

[InlineArray(3)]
internal struct AmbientColors
{
    private Vector3 color;
}

[StructLayout(LayoutKind.Explicit, Size = 0x28)]
internal struct StarBlock
{
    [FieldOffset(0x00)] public float ConstellationIntensity;
    [FieldOffset(0x04)] public float ConstellationCount;
    [FieldOffset(0x08)] public float StarCount;
    [FieldOffset(0x0C)] public float GalaxyIntensity;
    [FieldOffset(0x10)] public float StarIntensity;
    [FieldOffset(0x14)] public Vector4 MoonColor;
    [FieldOffset(0x24)] public float MoonBrightness;
}

[StructLayout(LayoutKind.Explicit, Size = 0x24)]
internal struct FogBlock
{
    [FieldOffset(0x00)] public Vector4 Color;
    [FieldOffset(0x10)] public float Distance;
    [FieldOffset(0x14)] public float Thickness;
    [FieldOffset(0x20)] public float Opacity;
}

[StructLayout(LayoutKind.Explicit, Size = 0x28)]
internal struct CloudBlock
{
    [FieldOffset(0x00)] public Vector3 PrimaryColor;
    [FieldOffset(0x0C)] public Vector3 SecondaryColor;
    [FieldOffset(0x18)] public float ShadowStop;
    [FieldOffset(0x1C)] public float Height;
    [FieldOffset(0x20)] public uint TextureId;
    [FieldOffset(0x24)] public uint SideTextureId;
}

[StructLayout(LayoutKind.Explicit, Size = 0x24)]
internal struct RainBlock
{
    [FieldOffset(0x00)] public float Raindrops;
    [FieldOffset(0x04)] public float Intensity;
    [FieldOffset(0x08)] public float Weight;
    [FieldOffset(0x0C)] public float Scatter;
    [FieldOffset(0x10)] public float Size;
    [FieldOffset(0x14)] public Vector4 Color;
}

[StructLayout(LayoutKind.Explicit, Size = 0x30)]
internal struct ParticleBlock
{
    [FieldOffset(0x00)] public float Intensity;
    [FieldOffset(0x04)] public float Weight;
    [FieldOffset(0x08)] public float Spread;
    [FieldOffset(0x0C)] public float Speed;
    [FieldOffset(0x10)] public float Size;
    [FieldOffset(0x14)] public Vector4 Color;
    [FieldOffset(0x24)] public float Glow;
    [FieldOffset(0x28)] public float Spin;
    [FieldOffset(0x2C)] public uint TextureId;
}

[StructLayout(LayoutKind.Explicit, Size = 0x0C)]
internal struct WindBlock
{
    [FieldOffset(0x00)] public float Direction;
    [FieldOffset(0x04)] public float Angle;
    [FieldOffset(0x08)] public float Speed;
}
