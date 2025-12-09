// Call shapes and default values ported from Brio (GPL-3.0, https://github.com/Etheirys/Brio).

using System.Numerics;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Lights;

namespace Phantasmagoria.Interop.Lighting;

internal sealed unsafe class LightFunctions
{
    private const float ConeFalloffDegrees = 0.5f;
    private const float CharacterShadowRange = 110f;
    private const float ShadowPlaneNear = 0.01f;
    private const float ShadowPlaneFar = 17f;

    private readonly delegate* unmanaged<GameLightType, byte*, GameLight*, GameLight*> create;

    public LightFunctions(ISigScanner scanner, CapabilityRegistry capabilities)
    {
        if (!scanner.TryScanText(Signatures.LightCreate, out var address))
        {
            capabilities.Report(CapabilityId.Light, CapabilityState.SignatureMissing);
            return;
        }

        create = (delegate* unmanaged<GameLightType, byte*, GameLight*, GameLight*>)address;
        capabilities.Report(CapabilityId.Light, CapabilityState.AwaitingSelfTest);
    }

    public GameLight* Create(LightShape shape, Vector3 position, LightLook look)
    {
        var light = create(ToGameType(shape), null, null);
        if (light == null || light->Render == null)
        {
            return null;
        }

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

        var drawObject = (DrawObject*)light;
        drawObject->UpdateCulling();
        drawObject->UpdateMaterials();
    }

    public static void Move(GameLight* light, Vector3 position) => light->Transform.Position = position;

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
