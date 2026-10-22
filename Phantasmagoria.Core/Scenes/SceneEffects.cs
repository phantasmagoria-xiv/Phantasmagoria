using System.Numerics;
using Phantasmagoria.Core.Effects;

namespace Phantasmagoria.Core.Scenes;

public static class SceneEffects
{
    // Lantern takes an effect's turn only this near unit length. Anything farther is not taken for a turn at all.
    public const float UnitTurnWithin = 0.01f;

    public static Quaternion? UnitTurn(Quaternion turn)
    {
        var length = turn.Length();
        return float.IsFinite(length) && MathF.Abs(length - 1f) <= UnitTurnWithin ? Quaternion.Normalize(turn) : null;
    }

    // An effect read from a file is brought within what may be drawn.
    public static SceneEffect Sound(this SceneEffect effect) => effect with
    {
        Rotation = effect.Rotation is { } turn ? UnitTurn(turn) : null,
        Look = effect.Look?.Clamped() is { IsPlain: false } look ? look : null,
        Playback = Enum.IsDefined(effect.Playback) ? effect.Playback : EffectPlayback.Loop,
    };

    // Effects of our own were dropped. One still in a saved scene is left out.
    private const string OurOwnFolder = "vfx/phantasmagoria/";

    public static Scene WithEffectsMadeSound(this Scene scene) =>
        scene with { Effects = [.. scene.Effects.Where(effect => !effect.Path.StartsWith(OurOwnFolder, StringComparison.Ordinal)).Select(Sound)] };
}
