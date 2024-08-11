// Layout ported from Ktisis (GPL-3.0, https://github.com/ktisis-tools/Ktisis).

using System.Numerics;
using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using GraphicsTransform = FFXIVClientStructs.FFXIV.Client.Graphics.Transform;

namespace Phantasmagoria.Interop.Lighting;

[StructLayout(LayoutKind.Explicit, Size = 0xA0)]
internal unsafe struct GameLight
{
    [FieldOffset(0x00)] public LightVirtualTable* VirtualTable;
    [FieldOffset(0x00)] public DrawObject DrawObject;
    [FieldOffset(0x50)] public GraphicsTransform Transform;
    [FieldOffset(0x90)] public LightRenderObject* Render;
}

[StructLayout(LayoutKind.Explicit)]
internal unsafe struct LightVirtualTable
{
    [FieldOffset(0x00)] public delegate* unmanaged<GameLight*, byte, nint> Destructor;
    [FieldOffset(0x08)] public delegate* unmanaged<GameLight*, void> CleanupRender;
}

[StructLayout(LayoutKind.Explicit, Size = 0xA0)]
internal unsafe struct LightRenderObject
{
    [FieldOffset(0x18)] public LightFlags Flags;
    [FieldOffset(0x1C)] public GameLightType Type;
    [FieldOffset(0x20)] public GraphicsTransform* Transform;
    [FieldOffset(0x28)] public Vector4 ColorAndIntensity;
    [FieldOffset(0x60)] public float ShadowPlaneNear;
    [FieldOffset(0x64)] public float ShadowPlaneFar;
    [FieldOffset(0x68)] public LightFalloff Falloff;
    [FieldOffset(0x70)] public Vector2 FlatSkewDegrees;
    [FieldOffset(0x80)] public float FalloffFactor;
    [FieldOffset(0x84)] public float ConeAngleDegrees;
    [FieldOffset(0x88)] public float ConeFalloffDegrees;
    [FieldOffset(0x8C)] public float Range;
    [FieldOffset(0x90)] public float CharacterShadowRange;
}

[Flags]
internal enum LightFlags
{
    Reflection = 1,
    Dynamic = 2,
    CharacterShadow = 4,
    ObjectShadow = 8,
}

internal enum GameLightType : uint
{
    Point = 2,
    Spot = 3,
    Flat = 4,
}

internal enum LightFalloff : uint
{
    Linear = 0,
    Quadratic = 1,
    Cubic = 2,
}
