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

    // Told the name of each button as it is drawn, so a tutorial can point at the button by that name.
    public static Action<string> Mark { get; set; } = _ => { };

    // A menu, a combo's list, a confirmation or any other popup, of any window.
    public static bool APopupIsOpen => ImGui.IsPopupOpen(string.Empty, ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel);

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

    // Wraps at the edge of the room it has rather than running past it.
    public static void Muted(string text) => MutedWrapped(text);

    public static void MutedWrapped(string text)
    {
        using var colour = ImRaii.PushColor(ImGuiCol.Text, Palette.Muted);
        ImGui.TextWrapped(text);
    }

    public static void Heading(string text)
    {
        using var colour = ImRaii.PushColor(ImGuiCol.Text, Palette.Accent);
        ImGui.TextWrapped(text.ToUpperInvariant());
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
            Mark(tip);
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
            Mark(VisiblePart(label));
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
            Mark(VisiblePart(label));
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

    // A button that keeps its icon and drops its label when the row is short of room, so it is never left out.
    public static bool IconTextOrIconButton(bool withLabel, FontAwesomeIcon icon, string label, string tip, string? whyNot = null, Vector4? colour = null, Vector4? fill = null)
    {
        if (withLabel)
        {
            return IconTextButton(icon, label, tip, whyNot, colour, fill);
        }

        var enabled = whyNot is null;
        bool pressed;
        using (ImRaii.PushId(label))
        using (ImRaii.Disabled(!enabled))
        using (ImRaii.PushColor(ImGuiCol.Button, fill ?? Palette.Lifted))
        using (ImRaii.PushColor(ImGuiCol.ButtonHovered, fill is { } bright ? Palette.Faded(bright, 0.85f) : Palette.Pressed))
        using (ImRaii.PushColor(ImGuiCol.Text, colour ?? Palette.Text))
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            pressed = ImGui.Button(icon.ToIconString(), new Vector2(IconButtonWidth, ImGui.GetFrameHeight()));
            Mark(label);
        }

        Tip(enabled ? $"{label}\n{tip}" : $"{label}\n{tip}\n{whyNot}");
        return pressed && enabled;
    }

    public static float PillWidth(string text) => ImGui.CalcTextSize(text).X + ImGui.GetFrameHeight();

    // A rounded label that can be clicked: a workspace to switch to, or a standing that opens its details.
    public static bool Pill(string text, Vector4 ink, Vector4 fill, string? tip = null)
    {
        bool pressed;
        using (ImRaii.PushStyle(ImGuiStyleVar.FrameRounding, ImGui.GetFrameHeight() / 2f))
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetFrameHeight() / 2f, ImGui.GetStyle().FramePadding.Y)))
        using (ImRaii.PushColor(ImGuiCol.Button, fill))
        using (ImRaii.PushColor(ImGuiCol.ButtonHovered, Vector4.Lerp(fill, Palette.Text, 0.12f) with { W = MathF.Max(fill.W, 0.5f) }))
        using (ImRaii.PushColor(ImGuiCol.ButtonActive, Vector4.Lerp(fill, Palette.Text, 0.2f) with { W = MathF.Max(fill.W, 0.6f) }))
        using (ImRaii.PushColor(ImGuiCol.Text, ink))
        {
            pressed = ImGui.Button(text);
            Mark(VisiblePart(text));
        }

        Tip(tip);
        return pressed;
    }

    // The text cut short with dots when it is wider than the room it has.
    public static string Fitted(string text, float width)
    {
        if (ImGui.CalcTextSize(text).X <= width)
        {
            return text;
        }

        for (var kept = text.Length - 1; kept > 0; kept--)
        {
            var shortened = $"{text[..kept].TrimEnd()}...";
            if (ImGui.CalcTextSize(shortened).X <= width)
            {
                return shortened;
            }
        }

        return string.Empty;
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

    // A width asked for, or what is left of the line if that is less.
    public static float Room(float width) => MathF.Max(1f, MathF.Min(width, ImGui.GetContentRegionAvail().X));

    // A field takes what the controls after it leave of the line. Too little, and it takes the whole line and they go below.
    public static bool FieldBeside(float trailing, float least = 120f)
    {
        var left = ImGui.GetContentRegionAvail().X - trailing;
        var beside = left >= Scaled(least);
        ImGui.SetNextItemWidth(beside ? left : -float.Epsilon);
        return beside;
    }

    // After a field laid out by FieldBeside.
    public static void BesideOrBelow(bool beside)
    {
        if (beside)
        {
            ImGui.SameLine();
        }
    }

    public static void RowDivider()

    {
        var width = ImGui.GetStyle().ItemSpacing.X;
        NextInRow(width + IconButtonWidth);
        UprightLine();
    }

    // The line that stands between two groups of controls on one line.
    public static void UprightLine()
    {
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
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrapWidth);
        Icon(icon, Palette.Accent);
        ImGui.SameLine();
        ImGui.TextWrapped(title);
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
        ImGui.SetNextItemWidth(Room(MathF.Max(width, Scaled(60f))));
        return ImGui.InputTextWithHint(id, hint, ref text, 64);
    }

    private static string VisiblePart(string label)
    {
        var hidden = label.IndexOf("##", StringComparison.Ordinal);
        return hidden < 0 ? label : label[..hidden];
    }
}
