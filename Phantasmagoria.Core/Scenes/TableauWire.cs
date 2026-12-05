using System.Collections.Immutable;
using System.Numerics;
using Google.Protobuf;
using Phantasmagoria.Core.Effects;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Core.Text;
using Wire = Phantasmagoria.V1;

namespace Phantasmagoria.Core.Scenes;

// Translates between the scene the plugin edits and the tableau document Lantern stores.
// Reading is forgiving: anything a tableau holds that this build cannot realise is left out.
public static class TableauWire
{
    private const float BrightestLight = 50f;
    private const float LongestLightRange = 40f;
    private const float FastestLightAnimation = 6f;
    private const float LargestScale = 20f;

    public static byte[] ToBytes(Scene scene) => ToWire(scene).ToByteArray();

    public static Scene? FromBytes(byte[] document)
    {
        try
        {
            var scene = FromWire(Wire.Tableau.Parser.ParseFrom(document));
            return SceneBudget.Admits(scene) ? scene : null;
        }
        catch (InvalidProtocolBufferException)
        {
            return null;
        }
    }

    public static Wire.Tableau ToWire(Scene scene)
    {
        var tableau = new Wire.Tableau();
        if (!scene.Environment.IsEmpty)
        {
            tableau.Environment = ToWire(scene.Environment);
        }

        tableau.Entities.AddRange(scene.Furnishings.Select(item => Zoned(item.Zone, ToWire(item))));
        tableau.Entities.AddRange(scene.Lights.Select(item => Zoned(item.Zone, ToWire(item))));
        tableau.Entities.AddRange(scene.Effects.Select(item => ToWire(item) is { } effect ? Zoned(item.Zone, effect) : null).OfType<Wire.Entity>());
        tableau.Cues.AddRange(scene.Cues.Select(Cues.CueWire.ToWire));
        tableau.Zones.AddRange(scene.Zones.Select(ToWire));
        if (scene.Tempo is { } tempo)
        {
            tableau.Tempo = PerformanceWire.ToWire(tempo);
        }

        return tableau;
    }

    public static Scene FromWire(Wire.Tableau tableau)
    {
        var entities = tableau.Entities.Where(entity => entity.Id.Length == 16 && IsFinite(entity.Transform?.Position)).ToArray();

        return new Scene
        {
            Environment = tableau.Environment is { } environment ? FromWire(environment) : EnvironmentOverride.Nothing,
            Furnishings = entities.Select(FurnishingFrom).OfType<SceneFurnishing>().ToImmutableList(),
            Lights = SceneBudget.ShadowsTrimmed(entities.Select(LightFrom).OfType<SceneLight>().ToImmutableList()),
            Effects = entities.Select(EffectFrom).OfType<SceneEffect>().ToImmutableList(),
            Cues = Cues.CueWire.FromWire(tableau.Cues),
            Tempo = PerformanceWire.TempoFrom(tableau.Tempo),
            Zones = tableau.Zones.Select(ZoneFrom).OfType<Zone>().DistinctBy(zone => zone.Id).ToImmutableList(),
        };
    }

    // The scale is always written, since Lantern takes no zone without one.
    public static Wire.Zone ToWire(Zone zone)
    {
        var written = new Wire.Zone
        {
            Id = ToWire(zone.Id),
            Shape = zone.Shape == ZoneShape.Box ? Wire.ZoneShape.Box : Wire.ZoneShape.Sphere,
            Transform = new Wire.Transform { Position = ToWire(zone.Centre), Rotation = ToWire(zone.Turn), Scale = ToWire(zone.Extent) },
            Falloff = zone.Falloff,
            Tag = (uint)ColourTag.Clean(zone.Tag),
        };
        if (!zone.Look.IsEmpty)
        {
            written.Environment = ToWire(zone.Look);
        }

        if (GroupPath.Clean(zone.Group) is { } group)
        {
            written.Group = group;
        }

        if (ItemName.Clean(zone.Name) is { } name)
        {
            written.Name = name;
        }

        if (ItemNote.Clean(zone.Note) is { } note)
        {
            written.Note = note;
        }

        if (zone.Strength < 1f)
        {
            written.Strength = zone.Strength;
        }

        return written;
    }

    public static Zone? ZoneFrom(Wire.Zone zone)
    {
        if (zone.Id.Length != 16
            || zone.Shape is not (Wire.ZoneShape.Sphere or Wire.ZoneShape.Box)
            || zone.Transform is not { Position: { } centre, Scale: { } extent } transform
            || !IsFinite(centre)
            || !IsFinite(extent))
        {
            return null;
        }

        var read = new Zone(
            GuidFrom(zone.Id),
            zone.Shape == Wire.ZoneShape.Box ? ZoneShape.Box : ZoneShape.Sphere,
            FromWire(centre),
            FromWire(extent),
            zone.Falloff,
            zone.Environment is { } look ? FromWire(look) : EnvironmentOverride.Nothing,
            RotationFrom(transform) is { } turned ? Zone.TurnOf(turned) : 0f,
            zone.HasGroup ? GroupPath.Clean(zone.Group) : null)
        {
            Name = zone.HasName ? ItemName.Clean(zone.Name) : null,
            Tag = zone.Tag <= ColourTag.Count ? (int)zone.Tag : ColourTag.None,
            Note = zone.HasNote ? ItemNote.Clean(zone.Note) : null,
            Strength = zone.HasStrength ? zone.Strength : 1f,
        };
        return read.WithinLimits();
    }

    private static Wire.Entity ToWire(SceneFurnishing furnishing) => PerformanceWire.Moving(furnishing.Motion, Described(furnishing.Name, furnishing.Tag, furnishing.Note, Labelled(furnishing.Group, new Wire.Entity
    {
        Id = ToWire(furnishing.Id),
        Transform = new Wire.Transform
        {
            Position = ToWire(furnishing.Placement.Position),
            Rotation = ToWire(furnishing.Placement.Rotation),
            Scale = ToWire(furnishing.Placement.Scale),
        },
        Furnishing = new Wire.Furnishing
        {
            Kind = furnishing.Model.Kind switch
            {
                FurnishingKind.Outdoor => Wire.FurnishingKind.Outdoor,
                FurnishingKind.Scenery => Wire.FurnishingKind.Scenery,
                FurnishingKind.Poster => Wire.FurnishingKind.Poster,
                FurnishingKind.Model => Wire.FurnishingKind.Model,
                FurnishingKind.Text => Wire.FurnishingKind.Text,
                _ => Wire.FurnishingKind.Indoor,
            },
            Text = furnishing.Model is { IsText: true, Text: { } sign } ? ToWire(sign) : null,
            Shape = PictureDigest.ToWire(furnishing.Model.Shape),
            Tint = furnishing.Model is { IsMade: true, Tint: { } tint } ? TintMark | (tint & 0xFFFFFF) : 0,
            ModelKey = furnishing.Model.ModelKey,
            ModelPath = furnishing.Model.ScenePath ?? string.Empty,
            Picture = PictureDigest.ToWire(furnishing.Model.Picture),
            Surface = furnishing.Model.IsCovered ? (uint)furnishing.Model.Surface : 0,
            Collides = furnishing.Collides && furnishing.Model.CanCollide,
            Hologram = furnishing.Hologram is { } hologram ? new Wire.Hologram { Opacity = hologram.Opacity, Flickers = hologram.Flickers } : null,
            Dye = (uint)FurnishingDye.Clean(furnishing.Dye, furnishing.Model),
        },
    })));

    private const uint TintMark = 0x0100_0000;

    private static Wire.TextSign ToWire(TextSign sign) => new()
    {
        Words = sign.Words,
        Font = sign.Font switch
        {
            TextFont.Axis => Wire.TextFont.Axis,
            TextFont.TrumpGothic => Wire.TextFont.TrumpGothic,
            TextFont.Miedinger => Wire.TextFont.Miedinger,
            _ => Wire.TextFont.Jupiter,
        },
        Align = sign.Align switch
        {
            TextAlign.Left => Wire.TextAlign.Left,
            TextAlign.Right => Wire.TextAlign.Right,
            _ => Wire.TextAlign.Centre,
        },
        Colour = sign.Colour,
        FadeTo = sign.FadeTo,
        OutlineColour = sign.OutlineColour,
        Outline = sign.Outline,
        ShadowColour = sign.ShadowColour,
        Shadow = sign.Shadow,
        GlowColour = sign.GlowColour,
        Glow = sign.Glow,
        BackingColour = sign.BackingColour,
        LetterSpacing = sign.LetterSpacing,
        LineSpacing = sign.LineSpacing == 1f ? 0f : sign.LineSpacing,
        Bold = sign.Bold,
        Italic = sign.Italic,
        FacesViewer = sign.FacesViewer,
        SelfLit = sign.SelfLit,
    };

    // A sign with no words, or in a font this plugin does not know, is no sign.
    private static TextSign? SignFrom(Wire.TextSign? sign)
    {
        TextFont? font = sign?.Font switch
        {
            Wire.TextFont.Axis => TextFont.Axis,
            Wire.TextFont.Jupiter => TextFont.Jupiter,
            Wire.TextFont.TrumpGothic => TextFont.TrumpGothic,
            Wire.TextFont.Miedinger => TextFont.Miedinger,
            _ => null,
        };
        if (sign is null || font is null)
        {
            return null;
        }

        var read = new TextSign
        {
            Words = sign.Words,
            Font = font.Value,
            Align = sign.Align switch
            {
                Wire.TextAlign.Left => TextAlign.Left,
                Wire.TextAlign.Right => TextAlign.Right,
                _ => TextAlign.Centre,
            },
            Colour = sign.Colour,
            FadeTo = sign.FadeTo,
            OutlineColour = sign.OutlineColour,
            Outline = sign.Outline,
            ShadowColour = sign.ShadowColour,
            Shadow = sign.Shadow,
            GlowColour = sign.GlowColour,
            Glow = sign.Glow,
            BackingColour = sign.BackingColour,
            LetterSpacing = sign.LetterSpacing,
            LineSpacing = sign.LineSpacing,
            Bold = sign.Bold,
            Italic = sign.Italic,
            FacesViewer = sign.FacesViewer,
            SelfLit = sign.SelfLit,
        }.Clean();
        return read.HasWords ? read : null;
    }

    // A picture that is no real digest, or a surface past any item's, leaves the item plain.
    private static FurnishingModel Covered(FurnishingModel item, Wire.Furnishing furnishing) =>
        furnishing.Surface < FurnishingModel.MostSurfaces ? item.Covered(PictureDigest.FromWire(furnishing.Picture), (int)furnishing.Surface) : item;

    private static SceneFurnishing? FurnishingFrom(Wire.Entity entity)
    {
        if (entity.Furnishing is not { } furnishing
            || furnishing.Kind is not (Wire.FurnishingKind.Indoor or Wire.FurnishingKind.Outdoor or Wire.FurnishingKind.Scenery or Wire.FurnishingKind.Poster or Wire.FurnishingKind.Model or Wire.FurnishingKind.Text)
            || furnishing.ModelKey > ushort.MaxValue
            || (furnishing.Kind == Wire.FurnishingKind.Scenery && !FurnishingModel.IsAScenePath(furnishing.ModelPath))
            || (furnishing.Kind == Wire.FurnishingKind.Poster && PictureDigest.FromWire(furnishing.Picture) is null)
            || (furnishing.Kind == Wire.FurnishingKind.Model && PictureDigest.FromWire(furnishing.Shape) is null)
            || (furnishing.Kind == Wire.FurnishingKind.Text && SignFrom(furnishing.Text) is null))
        {
            return null;
        }

        var model = furnishing.Kind switch
        {
            Wire.FurnishingKind.Scenery => FurnishingModel.Scenery(furnishing.ModelPath),
            Wire.FurnishingKind.Poster => FurnishingModel.Poster(PictureDigest.FromWire(furnishing.Picture)!),
            Wire.FurnishingKind.Model => FurnishingModel.Made(
                PictureDigest.FromWire(furnishing.Shape)!,
                PictureDigest.FromWire(furnishing.Picture),
                (furnishing.Tint & TintMark) != 0 ? furnishing.Tint & 0xFFFFFF : null),
            Wire.FurnishingKind.Text => FurnishingModel.Sign(SignFrom(furnishing.Text)!),
            Wire.FurnishingKind.Outdoor => Covered(new FurnishingModel(FurnishingKind.Outdoor, (ushort)furnishing.ModelKey), furnishing),
            _ => Covered(new FurnishingModel(FurnishingKind.Indoor, (ushort)furnishing.ModelKey), furnishing),
        };
        var placement = new Placement(
            FromWire(entity.Transform.Position),
            RotationFrom(entity.Transform) ?? Quaternion.Identity,
            entity.Transform.Scale is { } scale && IsFinite(scale)
                ? Vector3.Clamp(FromWire(scale), new Vector3(-LargestScale), new Vector3(LargestScale))
                : Vector3.One);
        return new SceneFurnishing(GuidFrom(entity.Id), model, placement, GroupOf(entity))
        {
            Motion = PerformanceWire.MotionOf(entity),
            Name = NameOf(entity),
            Tag = TagOf(entity),
            Note = NoteOf(entity),
            Collides = furnishing.Collides && model.CanCollide,
            Hologram = furnishing.Hologram is { } hologram ? Hologram.Of(hologram.Opacity, hologram.Flickers) : null,
            Dye = furnishing.Dye <= FurnishingDye.Most ? FurnishingDye.Clean((int)furnishing.Dye, model) : FurnishingDye.None,
            Zone = ZoneOf(entity),
        };
    }

    private static Wire.Entity ToWire(SceneLight light)
    {
        var transform = new Wire.Transform { Position = ToWire(light.Position) };
        if (light.Rotation is { } rotation)
        {
            transform.Rotation = ToWire(rotation);
        }

        var entity = Labelled(light.Group, new Wire.Entity
        {
            Id = ToWire(light.Id),
            Transform = transform,
            Light = new Wire.Light
            {
                Shape = light.Shape switch
                {
                    LightShape.Spot => Wire.LightShape.Spot,
                    LightShape.Flat => Wire.LightShape.Flat,
                    _ => Wire.LightShape.Point,
                },
                Color = ColourOf(light.Look.Color),
                Intensity = light.Look.Intensity,
                Range = light.Look.Range,
                FalloffFactor = light.Look.FalloffFactor,
                ConeAngleDegrees = light.Look.ConeAngleDegrees,
                Animation = light.Animation.Kind switch
                {
                    LightAnimationKind.Flicker => Wire.LightAnimationKind.Flicker,
                    LightAnimationKind.Pulse => Wire.LightAnimationKind.Pulse,
                    LightAnimationKind.ColourCycle => Wire.LightAnimationKind.ColourCycle,
                    _ => Wire.LightAnimationKind.Unspecified,
                },
                CyclesPerSecond = light.Animation.CyclesPerSecond,
                AnimationDepth = light.Animation.Depth,
                Gobo = (uint)light.Gobo,
                Picture = PictureDigest.ToWire(light.Picture),
                Shadows = light.Shadows switch
                {
                    LightShadows.People => Wire.LightShadows.People,
                    LightShadows.Everything => Wire.LightShadows.Everything,
                    _ => Wire.LightShadows.Unspecified,
                },
            },
        });
        PerformanceWire.Write(light.Animation, entity.Light);
        return PerformanceWire.Moving(light.Motion, Described(light.Name, light.Tag, light.Note, entity));
    }

    private static SceneLight? LightFrom(Wire.Entity entity)
    {
        if (entity.Light is not { Color: { } color } light
            || !IsFinite(color)
            || !float.IsFinite(light.FalloffFactor)
            || !float.IsFinite(light.ConeAngleDegrees))
        {
            return null;
        }

        LightShape? shape = light.Shape switch
        {
            Wire.LightShape.Point => LightShape.Point,
            Wire.LightShape.Spot => LightShape.Spot,
            Wire.LightShape.Flat => LightShape.Flat,
            _ => null,
        };
        if (shape is null)
        {
            return null;
        }

        var look = new LightLook(
            new Vector3(color.R, color.G, color.B),
            Within(light.Intensity, BrightestLight),
            Within(light.Range, LongestLightRange),
            light.FalloffFactor,
            light.ConeAngleDegrees);
        var animation = PerformanceWire.AnimationOf(light, FastestLightAnimation);
        return new SceneLight(GuidFrom(entity.Id), shape.Value, look, FromWire(entity.Transform.Position), animation, RotationFrom(entity.Transform), GroupOf(entity))
        {
            Motion = PerformanceWire.MotionOf(entity),
            Name = NameOf(entity),
            Tag = TagOf(entity),
            Note = NoteOf(entity),
            Gobo = GoboCatalogue.Known((int)Math.Min(light.Gobo, int.MaxValue)),
            Picture = PictureDigest.FromWire(light.Picture),
            Shadows = light.Shadows switch
            {
                Wire.LightShadows.People => LightShadows.People,
                Wire.LightShadows.Everything => LightShadows.Everything,
                _ => LightShadows.None,
            },
            Zone = ZoneOf(entity),
        };
    }

    private static Wire.Entity? ToWire(SceneEffect effect) =>
        EffectName.FromPath(effect.Path) is { } named
            ? PerformanceWire.Moving(effect.Motion, Described(effect.Name, effect.Tag, effect.Note, Labelled(effect.Group, new Wire.Entity
            {
                Id = ToWire(effect.Id),
                Transform = TransformOf(effect),
                Effect = Drawn(effect, new Wire.Effect
                {
                    Source = SourceOf(named.Family),
                    Name = named.Name,
                }),
            })))
            : null;

    private static Wire.Transform TransformOf(SceneEffect effect)
    {
        var transform = new Wire.Transform { Position = ToWire(effect.Position) };
        if (effect.Rotation is { } rotation)
        {
            transform.Rotation = ToWire(rotation);
        }

        if (effect.Drawn.Size != Vector3.One)
        {
            transform.Scale = ToWire(effect.Drawn.Size);
        }

        return transform;
    }

    // The size rides in the transform, so a look that only resizes sends no look of its own.
    private static Wire.Effect Drawn(SceneEffect effect, Wire.Effect wire)
    {
        var look = effect.Drawn with { Size = Vector3.One };
        if (!look.IsPlain)
        {
            wire.Look = new Wire.EffectLook
            {
                Tint = ColourOf(look.Colour),
                Speed = look.Speed == 1f ? 0f : look.Speed,
                Recolour = look.Recolour is { } colour ? ColourOf(colour) : null,
            };
        }

        wire.Playback = effect.Playback switch
        {
            EffectPlayback.Hold => Wire.EffectPlayback.Hold,
            EffectPlayback.OnCue => Wire.EffectPlayback.OnCue,
            _ => Wire.EffectPlayback.Unspecified,
        };
        return wire;
    }

    private static SceneEffect? EffectFrom(Wire.Entity entity)
    {
        if (entity.Effect is not { } effect
            || FamilyOf(effect.Source) is not { } family
            || !EffectName.IsPlain(family, effect.Name))
        {
            return null;
        }

        return new SceneEffect(GuidFrom(entity.Id), new EffectName(family, effect.Name).Path, FromWire(entity.Transform.Position), GroupOf(entity))
        {
            Rotation = entity.Transform.Rotation is { } turn ? SceneEffects.UnitTurn(new Quaternion(turn.X, turn.Y, turn.Z, turn.W)) : null,
            Look = LookOf(effect, entity.Transform.Scale),
            Playback = effect.Playback switch
            {
                Wire.EffectPlayback.Hold => EffectPlayback.Hold,
                Wire.EffectPlayback.OnCue => EffectPlayback.OnCue,
                _ => EffectPlayback.Loop,
            },
            Motion = PerformanceWire.MotionOf(entity),
            Name = NameOf(entity),
            Tag = TagOf(entity),
            Note = NoteOf(entity),
            Zone = ZoneOf(entity),
        };
    }

    private static Wire.EffectSource SourceOf(EffectFamily family) => family switch
    {
        EffectFamily.GroundMarker => Wire.EffectSource.GroundMarker,
        EffectFamily.Zone => Wire.EffectSource.Zone,
        _ => Wire.EffectSource.Common,
    };

    private static EffectFamily? FamilyOf(Wire.EffectSource source) => source switch
    {
        Wire.EffectSource.Common => EffectFamily.Common,
        Wire.EffectSource.GroundMarker => EffectFamily.GroundMarker,
        Wire.EffectSource.Zone => EffectFamily.Zone,
        _ => null,
    };

    // Unset parts draw as the game does: white and opaque, at the usual speed and size.
    private static EffectLook? LookOf(Wire.Effect effect, Wire.Vec3? scale)
    {
        static float OrOne(float value) => value == 0f ? 1f : value;
        var tint = effect.Look?.Tint is { } colour ? FromWire(colour) : Vector4.One;
        var look = new EffectLook
        {
            Tint = new Vector3(tint.X, tint.Y, tint.Z),
            Recolour = effect.Look?.Recolour is { } recolour ? OpaqueFrom(recolour) : null,
            Opacity = tint.W,
            Size = scale is null ? Vector3.One : new Vector3(OrOne(scale.X), OrOne(scale.Y), OrOne(scale.Z)),
            Speed = OrOne(effect.Look?.Speed ?? 0f),
        }.Clamped();
        return look.IsPlain ? null : look;
    }

    private static Wire.Environment ToWire(EnvironmentOverride look)
    {
        var environment = new Wire.Environment();
        if (look.Fog is { } fog)
        {
            environment.Fog = new Wire.Fog { Color = ColourOf(fog.Color), Distance = fog.Distance, Thickness = fog.Thickness, Opacity = fog.Opacity };
        }

        if (look.Ambient is { } ambient)
        {
            environment.Ambient = new Wire.Ambient { Color = ColourOf(ambient.Color), Saturation = ambient.Saturation };
        }

        if (look.SkyTextureId is { } sky)
        {
            environment.SkyTextureId = sky;
        }

        if (look.DayTimeSeconds is { } dayTime)
        {
            environment.DayTimeSeconds = dayTime;
        }

        if (look.WeatherId is { } weather)
        {
            environment.WeatherId = weather;
        }

        if (look.Sun is { } sun)
        {
            environment.Sun = new Wire.Sun { Sunlight = ColourOf(sun.SunlightColor), Moonlight = ColourOf(sun.MoonlightColor) };
        }

        if (look.Stars is { } stars)
        {
            environment.Stars = new Wire.Stars
            {
                ConstellationIntensity = stars.ConstellationIntensity,
                ConstellationCount = stars.ConstellationCount,
                StarCount = stars.StarCount,
                GalaxyIntensity = stars.GalaxyIntensity,
                StarIntensity = stars.StarIntensity,
                MoonColor = ColourOf(stars.MoonColor),
                MoonBrightness = stars.MoonBrightness,
            };
        }

        if (look.Clouds is { } clouds)
        {
            environment.Clouds = new Wire.Clouds
            {
                PrimaryColor = ColourOf(clouds.PrimaryColor),
                SecondaryColor = ColourOf(clouds.SecondaryColor),
                ShadowStop = clouds.ShadowStop,
                Height = clouds.Height,
                TextureId = clouds.TextureId,
                SideTextureId = clouds.SideTextureId,
            };
        }

        if (look.Rain is { } rain)
        {
            environment.Rain = new Wire.Rain
            {
                Raindrops = rain.Raindrops,
                Intensity = rain.Intensity,
                Weight = rain.Weight,
                Scatter = rain.Scatter,
                Size = rain.Size,
                Color = ColourOf(rain.Color),
            };
        }

        if (look.Particles is { } particles)
        {
            environment.Particles = new Wire.Particles
            {
                Intensity = particles.Intensity,
                Weight = particles.Weight,
                Spread = particles.Spread,
                Speed = particles.Speed,
                Size = particles.Size,
                Color = ColourOf(particles.Color),
                Glow = particles.Glow,
                Spin = particles.Spin,
                TextureId = particles.TextureId,
            };
        }

        if (look.Wind is { } wind)
        {
            environment.Wind = new Wire.Wind { Direction = wind.Direction, Angle = wind.Angle, Speed = wind.Speed };
        }

        if (look.Grade is { } grade)
        {
            environment.Grade = new Wire.Grade
            {
                Hue = grade.Hue,
                Saturation = grade.Saturation,
                Brightness = grade.Brightness,
                Contrast = grade.Contrast,
                Tint = ColourOf(grade.TintColor),
                TintStrength = grade.TintStrength,
                Sepia = grade.Sepia,
                Monochrome = grade.Monochrome,
                Crush = grade.Crush,
                Gain = grade.Gain,
            };
        }

        if (look.WeatherEffects?.Tidied() is { } effects)
        {
            environment.WeatherEffects = ToWire(effects);
        }

        if (look.Source?.Tidied() is { } source)
        {
            environment.Source = new Wire.LookSource { File = source.File, WeatherId = source.WeatherId };
            if (source.Hour is { } hour)
            {
                environment.Source.Hour = hour;
            }
        }

        return environment;
    }

    private static Wire.WeatherEffects ToWire(WeatherEffectsLook effects)
    {
        var written = new Wire.WeatherEffects
        {
            Near = effects.Near is { } near ? ToWire(near) : null,
            Far = effects.Far is { } far ? ToWire(far) : null,
            FadeSeconds = effects.FadeSeconds,
            HiddenUnderRoofs = effects.HiddenUnderRoofs,
            FlashRate = effects.FlashRate,
        };
        if (effects.FlashColour != Vector3.Zero)
        {
            written.FlashColor = ColourOf(effects.FlashColour);
        }

        return written;
    }

    private static Wire.WeatherEffectSlot ToWire(WeatherEffectSlot slot) => new()
    {
        Name = slot.Name,
        Tint = ColourOf(new Vector4(slot.Tint, slot.Opacity)),
        Size = slot.Size,
    };

    // Held to the same limits as when written, and a slot whose name could reach another file is no effect at all.
    private static WeatherEffectsLook EffectsFrom(Wire.WeatherEffects effects) => new WeatherEffectsLook(SlotFrom(effects.Near), SlotFrom(effects.Far))
    {
        FadeSeconds = effects.FadeSeconds,
        HiddenUnderRoofs = effects.HiddenUnderRoofs,
        FlashColour = effects.FlashColor is { } flash ? OpaqueFrom(flash) : Vector3.Zero,
        FlashRate = effects.FlashRate,
    }.Tidied();

    private static WeatherEffectSlot? SlotFrom(Wire.WeatherEffectSlot? slot) => slot is { Name.Length: > 0 }
        ? new WeatherEffectSlot(slot.Name)
        {
            Tint = slot.Tint is { } tint ? OpaqueFrom(tint) : Vector3.One,
            Opacity = slot.Tint?.A ?? 1f,
            Size = slot.Size == 0f ? 1f : slot.Size,
        }
        : null;

    private static EnvironmentOverride FromWire(Wire.Environment environment) => new(
        Fog: environment.Fog is { Color: { } fogColor } fog
            ? new FogLook(FromWire(fogColor), fog.Distance, fog.Thickness, fog.Opacity)
            : null,
        Ambient: environment.Ambient is { Color: { } ambientColor } ambient
            ? new AmbientLook(OpaqueFrom(ambientColor), ambient.Saturation)
            : null,
        SkyTextureId: environment.HasSkyTextureId ? environment.SkyTextureId : null,
        DayTimeSeconds: environment.HasDayTimeSeconds && environment.DayTimeSeconds is >= 0f and < 86400f ? environment.DayTimeSeconds : null,
        WeatherId: environment.HasWeatherId && environment.WeatherId <= byte.MaxValue ? (byte)environment.WeatherId : null,
        Sun: environment.Sun is { Sunlight: { } sunlight, Moonlight: { } moonlight }
            ? new SunLook(OpaqueFrom(sunlight), OpaqueFrom(moonlight))
            : null,
        Stars: environment.Stars is { MoonColor: { } moonColor } stars
            ? new StarLook(
                stars.ConstellationIntensity,
                stars.ConstellationCount,
                stars.StarCount,
                stars.GalaxyIntensity,
                stars.StarIntensity,
                FromWire(moonColor),
                stars.MoonBrightness)
            : null,
        Clouds: environment.Clouds is { PrimaryColor: { } primary, SecondaryColor: { } secondary } clouds
            ? new CloudLook(OpaqueFrom(primary), OpaqueFrom(secondary), clouds.ShadowStop, clouds.Height, clouds.TextureId, clouds.SideTextureId)
            : null,
        Rain: environment.Rain is { Color: { } rainColor } rain
            ? new RainLook(rain.Raindrops, rain.Intensity, rain.Weight, rain.Scatter, rain.Size, FromWire(rainColor))
            : null,
        Particles: environment.Particles is { Color: { } particleColor } particles
            ? new ParticleLook(
                particles.Intensity,
                particles.Weight,
                particles.Spread,
                particles.Speed,
                particles.Size,
                FromWire(particleColor),
                particles.Glow,
                particles.Spin,
                particles.TextureId)
            : null,
        Wind: environment.Wind is { } wind ? new WindLook(wind.Direction, wind.Angle, wind.Speed) : null,
        Grade: environment.Grade is { } grade ? GradeFrom(grade) : null,
        WeatherEffects: environment.WeatherEffects is { } effects ? EffectsFrom(effects) : null,
        Source: environment.Source is { } source ? new LookSource(source.File, source.WeatherId, source.HasHour ? source.Hour : null).Tidied() : null);

    // A grade that names no tint takes white. Past the limits it is held to them, as it would be when shown.
    private static GradeLook GradeFrom(Wire.Grade grade) => GradeLimits.Enforce(new GradeLook(
        grade.Hue,
        grade.Saturation,
        grade.Brightness,
        grade.Contrast,
        grade.Tint is { } tint ? OpaqueFrom(tint) : Vector3.One,
        grade.TintStrength,
        grade.Sepia,
        grade.Monochrome,
        grade.Crush,
        grade.Gain));

    // An ungrouped item writes no label at all, so tableaux without groups keep the bytes they always had.
    private static Wire.Entity Labelled(string? group, Wire.Entity entity)
    {
        if (GroupPath.Clean(group) is { } label)
        {
            entity.Group = label;
        }

        return entity;
    }

    private static string? GroupOf(Wire.Entity entity) => entity.HasGroup ? GroupPath.Clean(entity.Group) : null;

    // Likewise an item nobody has named, tagged or noted writes none of the three.
    private static Wire.Entity Described(string? name, int tag, string? note, Wire.Entity entity)
    {
        if (ItemName.Clean(name) is { } named)
        {
            entity.Name = named;
        }

        entity.Tag = (uint)ColourTag.Clean(tag);
        if (ItemNote.Clean(note) is { } noted)
        {
            entity.Note = noted;
        }

        return entity;
    }

    // An item on the main stage names no zone, so tableaux without zones keep the bytes they always had.
    private static Wire.Entity Zoned(Guid? zone, Wire.Entity entity)
    {
        if (zone is { } id)
        {
            entity.Zone = ToWire(id);
        }

        return entity;
    }

    private static Guid? ZoneOf(Wire.Entity entity) => entity.Zone.Length == 16 ? GuidFrom(entity.Zone) : null;

    private static string? NameOf(Wire.Entity entity) => entity.HasName ? ItemName.Clean(entity.Name) : null;

    private static int TagOf(Wire.Entity entity) => entity.Tag <= ColourTag.Count ? (int)entity.Tag : ColourTag.None;

    private static string? NoteOf(Wire.Entity entity) => entity.HasNote ? ItemNote.Clean(entity.Note) : null;

    private static float Within(float value, float most) => float.IsFinite(value) ? Math.Clamp(value, 0f, most) : 0f;

    private static bool IsFinite(Wire.Vec3? vector) =>
        vector is not null && float.IsFinite(vector.X) && float.IsFinite(vector.Y) && float.IsFinite(vector.Z);

    private static bool IsFinite(Wire.Color color) =>
        float.IsFinite(color.R) && float.IsFinite(color.G) && float.IsFinite(color.B) && float.IsFinite(color.A);

    private static Quaternion? RotationFrom(Wire.Transform transform)
    {
        if (transform.Rotation is not { } turn)
        {
            return null;
        }

        var rotation = new Quaternion(turn.X, turn.Y, turn.Z, turn.W);
        var length = rotation.Length();
        return float.IsFinite(length) && length > 0.001f ? Quaternion.Normalize(rotation) : null;
    }

    private static ByteString ToWire(Guid id) => ByteString.CopyFrom(id.ToByteArray(bigEndian: true));

    private static Guid GuidFrom(ByteString id) => new(id.Span, bigEndian: true);

    private static Wire.Vec3 ToWire(Vector3 vector) => new() { X = vector.X, Y = vector.Y, Z = vector.Z };

    private static Vector3 FromWire(Wire.Vec3 vector) => new(vector.X, vector.Y, vector.Z);

    private static Wire.Quat ToWire(Quaternion rotation) => new() { X = rotation.X, Y = rotation.Y, Z = rotation.Z, W = rotation.W };

    private static Wire.Color ColourOf(Vector3 color) => new() { R = color.X, G = color.Y, B = color.Z, A = 1f };

    private static Wire.Color ColourOf(Vector4 color) => new() { R = color.X, G = color.Y, B = color.Z, A = color.W };

    private static Vector4 FromWire(Wire.Color color) => new(color.R, color.G, color.B, color.A);

    private static Vector3 OpaqueFrom(Wire.Color color) => new(color.R, color.G, color.B);
}
