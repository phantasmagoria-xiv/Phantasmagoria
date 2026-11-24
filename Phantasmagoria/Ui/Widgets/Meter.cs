using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Theme;

namespace Phantasmagoria.Ui.Widgets;

// A budget shown as an icon, a short bar and the count, coloured as the stage fills.
// The small one is as wide as its count: the count alone while there is room, and the limit beside it once it is near.
internal static class Meter
{
    public static float Width => Kit.Scaled(118f);

    public static void Draw(FontAwesomeIcon icon, BudgetGauge gauge, string noun, bool small = false, string? tip = null)
    {
        var count = small && gauge.Level == BudgetLevel.Roomy ? gauge.Used.ToString() : $"{gauge.Used}/{gauge.Limit}";
        var barWidth = Kit.Scaled(small ? 22f : 40f);
        var width = small ? Kit.Scaled(32f) + barWidth + ImGui.CalcTextSize(count).X : Width;
        var colour = gauge.Level switch
        {
            BudgetLevel.Full => Palette.Bad,
            BudgetLevel.NearlyFull => Palette.Caution,
            _ => Palette.Good,
        };

        var corner = ImGui.GetCursorScreenPos();
        var height = ImGui.GetFrameHeight();
        ImGui.Dummy(new Vector2(width, height));
        Kit.Tip(tip ?? gauge.Describe(noun));

        var canvas = ImGui.GetWindowDrawList();
        var textTop = corner.Y + (height - ImGui.GetFontSize()) / 2f;
        ImGui.PushFont(UiBuilder.IconFont);
        canvas.AddText(new Vector2(corner.X, textTop), Palette.Packed(Palette.Muted), icon.ToIconString());
        ImGui.PopFont();

        var barLeft = corner.X + Kit.Scaled(20f);
        var barRight = barLeft + barWidth;
        var barTop = corner.Y + height / 2f - Kit.Scaled(3f);
        var barBottom = barTop + Kit.Scaled(6f);
        var rounding = Kit.Scaled(3f);
        canvas.AddRectFilled(new Vector2(barLeft, barTop), new Vector2(barRight, barBottom), Palette.Packed(Palette.Pressed), rounding);
        if (gauge.Fraction > 0f)
        {
            var filledTo = barLeft + MathF.Max((barRight - barLeft) * gauge.Fraction, rounding * 2f);
            canvas.AddRectFilled(new Vector2(barLeft, barTop), new Vector2(filledTo, barBottom), Palette.Packed(colour), rounding);
        }

        canvas.AddText(new Vector2(barRight + Kit.Scaled(6f), textTop), Palette.Packed(gauge.Level == BudgetLevel.Roomy ? Palette.Muted : colour), count);
    }
}
