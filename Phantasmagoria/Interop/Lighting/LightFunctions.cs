// Call shapes and default values ported from Ktisis (GPL-3.0, https://github.com/ktisis-tools/Ktisis).

using System.Numerics;
using Dalamud.Game;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.Memory;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Lights;

namespace Phantasmagoria.Interop.Lighting;

internal sealed unsafe class LightFunctions
{
    private const float ConeFalloffDegrees = 0.5f;
    private const float CharacterShadowRange = 110f;
    private const float ShadowPlaneNear = 0.01f;
    private const float ShadowPlaneFar = 17f;

    private const int SceneFlagsOffset = 0x38;
    private const ulong NeedsUpdateFlag = 2;

    private readonly delegate* unmanaged<GameLight*, GameLight*> construct;
    private readonly delegate* unmanaged<GameLight*, byte> initialize;
    private readonly delegate* unmanaged<GameLight*, nint> spawn;
    private static delegate* unmanaged<GameLight*, void> updateCulling;
    private static delegate* unmanaged<GameLight*, void> updateMaterials;

    public LightFunctions(ISigScanner scanner, CapabilityRegistry capabilities)
    {
        var resolved =
            scanner.TryScanText(Signatures.LightConstruct, out var constructAddress)
            & scanner.TryScanText(Signatures.LightInitialize, out var initializeAddress)
            & scanner.TryScanText(Signatures.LightSpawn, out var spawnAddress)
            & scanner.TryScanText(Signatures.LightUpdateCulling, out var cullingAddress)
            & scanner.TryScanText(Signatures.LightUpdateMaterials, out var materialsAddress);
        if (!resolved)
        {
            capabilities.Report(CapabilityId.Light, CapabilityState.SignatureMissing);
            return;
        }

        construct = (delegate* unmanaged<GameLight*, GameLight*>)constructAddress;
        initialize = (delegate* unmanaged<GameLight*, byte>)initializeAddress;
        spawn = (delegate* unmanaged<GameLight*, nint>)spawnAddress;
        updateCulling = (delegate* unmanaged<GameLight*, void>)cullingAddress;
        updateMaterials = (delegate* unmanaged<GameLight*, void>)materialsAddress;
        capabilities.Report(CapabilityId.Light, CapabilityState.AwaitingSelfTest);
    }

    public GameLight* Create(LightShape shape, Vector3 position, LightLook look)
    {
        var light = (GameLight*)IMemorySpace.GetDefaultSpace()->Malloc<GameLight>();
        if (light == null)
        {
            return null;
        }

        construct(light);
        initialize(light);
        spawn(light);
        if (light->Render == null)
        {
            Destroy(light);
            return null;
        }

        *(ulong*)((nint)light + SceneFlagsOffset) |= NeedsUpdateFlag;

        light->Transform.Position = position;
        light->Transform.Rotation = PointingDown;

        var render = light->Render;
        render->Type = ToGameType(shape);
        render->Transform = &light->Transform;
        render->Flags = LightFlags.Reflection;
        render->Falloff = LightFalloff.Quadratic;
        render->ConeFalloffDegrees = ConeFalloffDegrees;
        render->FlatSkewDegrees = Vector2.Zero;
        render->CharacterShadowRange = CharacterShadowRange;
        render->ShadowPlaneNear = ShadowPlaneNear;
        render->ShadowPlaneFar = ShadowPlaneFar;

        Apply(light, look);
        return light;
    }

    public static void Apply(GameLight* light, LightLook look)
    {
        var render = light->Render;
        render->ColorAndIntensity = new Vector4(look.Color, look.Intensity);
        render->Range = look.Range;
        render->FalloffFactor = look.FalloffFactor;
        render->ConeAngleDegrees = look.ConeAngleDegrees;

        updateCulling(light);
        updateMaterials(light);
    }

    public static void SetVisible(GameLight* light, bool visible) => light->DrawObject.IsVisible = visible;

    public static void Destroy(GameLight* light)
    {
        light->VirtualTable->CleanupRender(light);
        light->VirtualTable->Destructor(light, 1);
    }

    private static Quaternion PointingDown => Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f);

    private static GameLightType ToGameType(LightShape shape) => shape switch
    {
        LightShape.Spot => GameLightType.Spot,
        LightShape.Flat => GameLightType.Flat,
        _ => GameLightType.Point,
    };
}
