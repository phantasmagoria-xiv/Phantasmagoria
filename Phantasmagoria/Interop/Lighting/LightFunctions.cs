using System.Numerics;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Graphics;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Common.Math;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Lights;
using GameLight = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Light;
using LightShape = Phantasmagoria.Core.Lights.LightShape;
using Quaternion = System.Numerics.Quaternion;
using Vector2 = System.Numerics.Vector2;
using RenderShape = FFXIVClientStructs.FFXIV.Client.Graphics.Render.LightShape;
using Vector3 = System.Numerics.Vector3;

namespace Phantasmagoria.Interop.Lighting;

internal sealed unsafe class LightFunctions
{
    private const float ConeSoftnessDegrees = 10f;
    private const float ShadowNear = 0.1f;
    private const float ShadowFar = 30f;
    private const float CharacterShadowReach = 30f;

    private readonly delegate* unmanaged<RenderShape, byte*, GameLight*, GameLight*> create;

    public LightFunctions(ISigScanner scanner, CapabilityRegistry capabilities)
    {
        if (!scanner.TryScanText(Signatures.LightCreate, out var address))
        {
            capabilities.Report(CapabilityId.Light, CapabilityState.SignatureMissing);
            return;
        }

        create = (delegate* unmanaged<RenderShape, byte*, GameLight*, GameLight*>)address;
        capabilities.Report(CapabilityId.Light, CapabilityState.AwaitingSelfTest);
    }

    public GameLight* Create(LightShape shape, Vector3 position, Quaternion aim, LightLook look)
    {
        if (create == null)
        {
            return null;
        }

        var light = create(GameShapeOf(shape), null, null);
        if (light == null)
        {
            return null;
        }

        var render = light->RenderLight;
        if (render == null)
        {
            Destroy(light);
            return null;
        }

        light->Position = position;
        light->Rotation = aim;
        light->Scale = Vector3.One;

        render->Transform = (Transform*)&light->Position;
        render->LightFlags = LightFlags.SpecularHighlights;
        render->FalloffType = LightFalloffType.Quadratic;
        render->AngularFalloffDegrees = ConeSoftnessDegrees;
        render->FlatLightSkewAngleDegrees = Vector2.Zero;
        render->ShadowPlaneNear = ShadowNear;
        render->ShadowPlaneFar = ShadowFar;
        render->CharacterShadowRange = CharacterShadowReach;

        light->NotifyTransformChanged();
        Apply(light, look);
        return light;
    }

    public static void Apply(GameLight* light, LightLook look)
    {
        var render = light->RenderLight;
        if (render == null)
        {
            return;
        }

        var reach = new Vector3(MathF.Max(look.Range, 0f));
        render->Color = look.Color;
        render->Intensity = look.Intensity;
        render->Range = look.Range;
        render->MaxRange = new AxisAlignedBounds(-reach, reach);
        render->FalloffFactor = look.FalloffFactor;
        render->SpotLightAngleDegrees = look.ConeAngleDegrees;

        light->UpdateCulling();
        light->UpdateMaterials();
    }

    public static void Move(GameLight* light, Vector3 position, Quaternion aim)
    {
        light->Position = position;
        light->Rotation = aim;
        light->NotifyTransformChanged();
    }

    public static void SetVisible(GameLight* light, bool visible) => light->IsVisible = visible;

    public static void Shadow(GameLight* light, LightShadows shadows)
    {
        var render = light->RenderLight;
        if (render == null)
        {
            return;
        }

        render->LightFlags = shadows switch
        {
            LightShadows.People => LightFlags.SpecularHighlights | LightFlags.DynamicShadows | LightFlags.CharacterShadows,
            LightShadows.Everything => LightFlags.SpecularHighlights | LightFlags.DynamicShadows | LightFlags.CharacterShadows | LightFlags.ObjectShadows,
            _ => LightFlags.SpecularHighlights,
        };
        light->UpdateMaterials();
    }

    public static LightFlags FlagsOf(GameLight* light) => light->RenderLight == null ? default : light->RenderLight->LightFlags;

    public static void Destroy(GameLight* light)
    {
        light->CleanupRender();
        light->Dtor(1);
    }

    private static RenderShape GameShapeOf(LightShape shape) => shape switch
    {
        LightShape.Spot => RenderShape.SpotLight,
        LightShape.Flat => RenderShape.FlatLight,
        _ => RenderShape.PointLight,
    };
}
