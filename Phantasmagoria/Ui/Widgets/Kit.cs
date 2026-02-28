using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Ui.Theme;

namespace Phantasmagoria.Ui.Widgets;

internal static class Kit
{
    private const float TooltipWidthInFontSizes = 24f;

    public static float Scale => ImGuiHelpers.GlobalScale;

    public static float IconButtonWidth => MathF.Round(ImGui.GetFrameHeight() * 1.2f);

    public static float Scaled(float pixels) => pixels * Scale;

    public static void Tip(string? text)
    {
        if (string.IsNullOrEmpty(text) || !ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            return;
        }

        using var tooltip = ImRaii.Tooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * TooltipWidthInFontSizes);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
    }

    public static void Muted(string text) => ImGui.TextColored(Palette.Muted, text);

    public static void MutedWrapped(string text)
    {
        using var colour = ImRaii.PushColor(ImGuiCol.Text, Palette.Muted);
        ImGui.TextWrapped(text);
    }

    public static void Heading(string text)
    {
        ImGui.TextColored(Palette.Accent, text.ToUpperInvariant());
    }

    public static void Icon(FontAwesomeIcon icon, Vector4? colour = null)
    {
        using var font = ImRaii.PushFont(UiBuilder.IconFont);
        ImGui.TextColored(colour ?? Palette.Muted, icon.ToIconString());
    }

    public static float IconWidth(FontAwesomeIcon icon)
    {
        using var font = ImRaii.PushFont(UiBuilder.IconFont);
        return ImGui.CalcTextSize(icon.ToIconString()).X;
    }

    // An icon-only button. When it cannot be used, the tooltip says why instead of what it does.
    public static bool IconButton(FontAwesomeIcon icon, string tip, string? whyNot = null, bool lit = false, Vector4? colour = null, bool bare = false)
    {
        var enabled = whyNot is null;
        bool pressed;
        using (ImRaii.PushId(tip))
        using (ImRaii.Disabled(!enabled))
        using (ImRaii.PushColor(ImGuiCol.Button, lit ? Palette.Faded(Palette.Accent, 0.3f) : bare ? Palette.Clear : Palette.Lifted))
        using (ImRaii.PushColor(ImGuiCol.Text, colour ?? (lit ? Palette.Accent : Palette.Text)))
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            pressed = ImGui.Button(icon.ToIconString(), new Vector2(IconButtonWidth, ImGui.GetFrameHeight()));
        }

        Tip(enabled ? tip : $"{tip}\n{whyNot}");
        return pressed && enabled;
    }

    public static float ButtonWidth(string label) => ImGui.CalcTextSize(label, true).X + ImGui.GetStyle().FramePadding.X * 2f;

    public static float IconTextButtonWidth(FontAwesomeIcon icon, string label) =>
        IconWidth(icon) + ImGui.GetStyle().ItemInnerSpacing.X + ButtonWidth(label);

    public static bool Button(string label, string? tip = null, string? whyNot = null, Vector4? colour = null)
    {
        var enabled = whyNot is null;
        bool pressed;
        using (ImRaii.Disabled(!enabled))
        using (ImRaii.PushColor(ImGuiCol.Text, colour ?? Palette.Text))
        {
            pressed = ImGui.Button(label);
        }

        Tip(enabled ? tip : tip is null ? whyNot : $"{tip}\n{whyNot}");
        return pressed && enabled;
    }

    public static bool IconTextButton(FontAwesomeIcon icon, string label, string? tip = null, string? whyNot = null, Vector4? colour = null, Vector4? fill = null)
    {
        var enabled = whyNot is null;
        var tint = colour ?? Palette.Text;
        var size = new Vector2(IconTextButtonWidth(icon, label), ImGui.GetFrameHeight());
        var corner = ImGui.GetCursorScreenPos();
        bool pressed;
        using (ImRaii.Disabled(!enabled))
        using (ImRaii.PushColor(ImGuiCol.Button, fill ?? Palette.Lifted))
        using (ImRaii.PushColor(ImGuiCol.ButtonHovered, fill is { } bright ? Palette.Faded(bright, 0.85f) : Palette.Pressed))
        using (ImRaii.PushColor(ImGuiCol.ButtonActive, fill is { } held ? Palette.Faded(held, 0.7f) : Palette.Faded(Palette.Accent, 0.45f)))
        {
            pressed = ImGui.Button($"##{label}", size);
        }

        var padding = ImGui.GetStyle().FramePadding;
        var ink = Palette.Packed(enabled ? tint : Palette.Faded(tint, 0.45f));
        var canvas = ImGui.GetWindowDrawList();
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            canvas.AddText(corner + padding, ink, icon.ToIconString());
        }

        canvas.AddText(corner + padding + new Vector2(IconWidth(icon) + ImGui.GetStyle().ItemInnerSpacing.X, 0f), ink, VisiblePart(label));
        Tip(enabled ? tip : tip is null ? whyNot : $"{tip}\n{whyNot}");
        return pressed && enabled;
    }

    // Keeps a row of controls on one line while they fit, and wraps to the next line when they do not.
    public static void NextInRow(float widthOfNext)
    {
        ImGui.SameLine();
        if (ImGui.GetContentRegionAvail().X < widthOfNext)
        {
            ImGui.NewLine();
        }
    }

    public static void RowDivider()
    {
        var width = ImGui.GetStyle().ItemSpacing.X;
        NextInRow(width + IconButtonWidth);
        var top = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddLine(top + new Vector2(0f, 2f * Scale), top + new Vector2(0f, ImGui.GetFrameHeight() - 2f * Scale), Palette.Packed(Palette.Border));
        ImGui.Dummy(new Vector2(1f, ImGui.GetFrameHeight()));
    }

    public static void EmptyState(FontAwesomeIcon icon, string title, string whatToDo)
    {
        var available = ImGui.GetContentRegionAvail();
        var wrapWidth = MathF.Min(available.X, Scaled(420f));
        ImGui.Dummy(new Vector2(0f, MathF.Max(0f, MathF.Min(available.Y * 0.2f, Scaled(40f)))));
        var indent = MathF.Max(0f, (available.X - wrapWidth) / 2f);
        using var group = ImRaii.PushIndent(indent, false);
        Icon(icon, Palette.Accent);
        ImGui.SameLine();
        ImGui.TextUnformatted(title);
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrapWidth);
        ImGui.TextColored(Palette.Muted, whatToDo);
        ImGui.PopTextWrapPos();
    }

    public static void Notice(FontAwesomeIcon icon, string text, Vector4 colour)
    {
        Icon(icon, colour);
        ImGui.SameLine();
        ImGui.PushTextWrapPos(0f);
        ImGui.TextColored(colour, text);
        ImGui.PopTextWrapPos();
    }

    public static void Swatch(string id, Vector3 colour, float side)
    {
        ImGui.ColorButton(id, new Vector4(colour, 1f), ImGuiColorEditFlags.NoTooltip | ImGuiColorEditFlags.NoDragDrop, new Vector2(side, side));
    }

    public static bool Search(string id, string hint, ref string text, float width)
    {
        ImGui.SetNextItemWidth(MathF.Max(width, Scaled(60f)));
        return ImGui.InputTextWithHint(id, hint, ref text, 64);
    }

    private static string VisiblePart(string label)
    {
        var hidden = label.IndexOf("##", StringComparison.Ordinal);
        return hidden < 0 ? label : label[..hidden];
    }
}
