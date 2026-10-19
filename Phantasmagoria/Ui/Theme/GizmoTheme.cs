using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Phantasmagoria.Ui.Theme;

// The handle library keeps one style for every plugin in the game, and Dalamud's binding does not expose it.
// So the style is reached through the library's own export, worn only while our handle is drawn, and put back.
internal static unsafe class GizmoTheme
{
    private const string Library = "cimguizmo.dll";
    private const string StyleExport = "ImGuizmo_GetStyle";
    private const float ThinnestBelievable = 0.25f;
    private const float ThickestBelievable = 32f;

    private static readonly Vector4 AlongX = Palette.Bad;
    private static readonly Vector4 AlongY = Palette.Good;
    private static readonly Vector4 AlongZ = Palette.Cool;

    private static readonly Style Ours = new()
    {
        TranslationLineThickness = 3f,
        TranslationLineArrowSize = 7f,
        RotationLineThickness = 3f,
        RotationOuterLineThickness = 2f,
        ScaleLineThickness = 3f,
        ScaleLineCircleSize = 6f,
        HatchedAxisLineThickness = 5f,
        CenterCircleSize = 5f,
        DirectionX = AlongX,
        DirectionY = AlongY,
        DirectionZ = AlongZ,
        PlaneX = Palette.Faded(AlongX, 0.34f),
        PlaneY = Palette.Faded(AlongY, 0.34f),
        PlaneZ = Palette.Faded(AlongZ, 0.34f),
        Selection = Palette.Accent,
        Inactive = Palette.Faded(Palette.Muted, 0.55f),
        TranslationLine = Palette.Faded(Palette.Accent, 0.7f),
        ScaleLine = Palette.Faded(Palette.Accent, 0.7f),
        RotationUsingBorder = Palette.Accent,
        RotationUsingFill = Palette.Faded(Palette.Accent, 0.3f),
        HatchedAxisLines = Palette.Faded(Palette.Base, 0.5f),
        Text = Palette.Text,
        TextShadow = Palette.Base,
    };

    // X, Y and Z, in that order.
    public static readonly IReadOnlyList<Vector4> Axes = [AlongX, AlongY, AlongZ];

    private static readonly Lazy<nint> SharedStyle = new(Find);

    public static Worn Wear()
    {
        var shared = (Style*)SharedStyle.Value;
        if (shared == null || !LooksLikeAStyle(*shared))
        {
            return default;
        }

        var theirs = *shared;
        *shared = Ours with
        {
            TranslationLineThickness = Ours.TranslationLineThickness * Scale,
            TranslationLineArrowSize = Ours.TranslationLineArrowSize * Scale,
            RotationLineThickness = Ours.RotationLineThickness * Scale,
            RotationOuterLineThickness = Ours.RotationOuterLineThickness * Scale,
            ScaleLineThickness = Ours.ScaleLineThickness * Scale,
            ScaleLineCircleSize = Ours.ScaleLineCircleSize * Scale,
            HatchedAxisLineThickness = Ours.HatchedAxisLineThickness * Scale,
            CenterCircleSize = Ours.CenterCircleSize * Scale,
        };
        return new Worn(shared, theirs);
    }

    private static float Scale => Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale;

    private static nint Find()
    {
        try
        {
            foreach (ProcessModule module in Process.GetCurrentProcess().Modules)
            {
                if (string.Equals(module.ModuleName, Library, StringComparison.OrdinalIgnoreCase)
                    && NativeLibrary.TryGetExport(module.BaseAddress, StyleExport, out var export))
                {
                    return ((delegate* unmanaged[Cdecl]<nint>)export)();
                }
            }
        }
        catch (Exception)
        {
        }

        return nint.Zero;
    }

    // A library built with another layout would not have sensible sizes and colours where these are read.
    private static bool LooksLikeAStyle(in Style style)
    {
        ReadOnlySpan<float> sizes =
        [
            style.TranslationLineThickness, style.TranslationLineArrowSize, style.RotationLineThickness, style.RotationOuterLineThickness,
            style.ScaleLineThickness, style.ScaleLineCircleSize, style.HatchedAxisLineThickness, style.CenterCircleSize,
        ];
        foreach (var size in sizes)
        {
            if (!(size >= ThinnestBelievable && size <= ThickestBelievable))
            {
                return false;
            }
        }

        return IsAColour(style.DirectionX) && IsAColour(style.Selection) && IsAColour(style.TextShadow);
    }

    private static bool IsAColour(Vector4 colour) =>
        colour.X is >= 0f and <= 1f && colour.Y is >= 0f and <= 1f && colour.Z is >= 0f and <= 1f && colour.W is >= 0f and <= 1f;

    internal readonly struct Worn(Style* shared, Style theirs) : IDisposable
    {
        public void Dispose()
        {
            if (shared != null)
            {
                *shared = theirs;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Style
    {
        public float TranslationLineThickness;
        public float TranslationLineArrowSize;
        public float RotationLineThickness;
        public float RotationOuterLineThickness;
        public float ScaleLineThickness;
        public float ScaleLineCircleSize;
        public float HatchedAxisLineThickness;
        public float CenterCircleSize;
        public Vector4 DirectionX;
        public Vector4 DirectionY;
        public Vector4 DirectionZ;
        public Vector4 PlaneX;
        public Vector4 PlaneY;
        public Vector4 PlaneZ;
        public Vector4 Selection;
        public Vector4 Inactive;
        public Vector4 TranslationLine;
        public Vector4 ScaleLine;
        public Vector4 RotationUsingBorder;
        public Vector4 RotationUsingFill;
        public Vector4 HatchedAxisLines;
        public Vector4 Text;
        public Vector4 TextShadow;
    }
}
