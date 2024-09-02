using System.Numerics;

namespace Phantasmagoria.Core.Environment;

public readonly record struct FogLook(Vector4 Color, float Distance, float Thickness, float Opacity);

public readonly record struct AmbientLook(Vector3 Color, float Saturation);

public readonly record struct EnvironmentSample(FogLook Fog, AmbientLook Ambient, uint SkyTextureId);
