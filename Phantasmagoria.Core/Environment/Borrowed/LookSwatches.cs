using System.Numerics;

namespace Phantasmagoria.Core.Environment.Borrowed;

public readonly record struct Swatch(string Name, Vector3 Colour);

// A few colours that say what a look is like at a glance: its light, haze and clouds, and what its grade does to
// skin, leaves and sky. Light brighter than white is shown at its hue.
public static class LookSwatches
{
    private static readonly (string Name, Vector3 Colour)[] Graded =
    [
        ("Skin under the grade", new Vector3(0.87f, 0.66f, 0.53f)),
        ("Leaves under the grade", new Vector3(0.3f, 0.55f, 0.25f)),
        ("Sky under the grade", new Vector3(0.45f, 0.65f, 0.9f)),
    ];

    public static IReadOnlyList<Swatch> Of(EnvironmentOverride look)
    {
        var swatches = new List<Swatch>();
        if (look.Sun is { } sun)
        {
            swatches.Add(new Swatch("Sunlight", AtMostWhite(sun.SunlightColor)));
            if (VisibilityFloor.LuminanceOf(sun.MoonlightColor) > 0f)
            {
                swatches.Add(new Swatch("Moonlight", AtMostWhite(sun.MoonlightColor)));
            }
        }

        if (look.Fog is { } fog)
        {
            swatches.Add(new Swatch("Fog", AtMostWhite(new Vector3(fog.Color.X, fog.Color.Y, fog.Color.Z))));
        }

        if (look.Clouds is { } clouds)
        {
            swatches.Add(new Swatch("Clouds", AtMostWhite(clouds.PrimaryColor)));
        }

        if (look.Grade is { IsNeutral: false } grade)
        {
            swatches.AddRange(Graded.Select(sample => new Swatch(sample.Name, GradePreview.Of(grade, sample.Colour))));
        }

        return swatches;
    }

    private static Vector3 AtMostWhite(Vector3 colour)
    {
        colour = Vector3.Max(colour, Vector3.Zero);
        var brightest = Math.Max(colour.X, Math.Max(colour.Y, colour.Z));
        return brightest > 1f ? colour / brightest : colour;
    }
}
