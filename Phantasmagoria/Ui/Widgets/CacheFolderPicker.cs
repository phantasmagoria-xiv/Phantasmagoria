using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Phantasmagoria.Core.Loading;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Theme;

namespace Phantasmagoria.Ui.Widgets;

// Where downloads are kept, chosen the way Penumbra and other plugins choose theirs: typed or browsed to, and taken up
// the next time the plugin loads.
internal sealed class CacheFolderPicker(CacheFolder cache)
{
    private const int LongestTyped = 260;
    private readonly FileDialogManager dialogs = new();
    private string? typed;

    public void Draw()
    {
        typed ??= cache.Choices.MovingTo ?? cache.Root;
        Kit.MutedWrapped("Pictures, models and venue scenes the service downloads are kept here, so a venue you've visited loads at once next time. "
            + "Pick a folder on a fast drive with room to spare, with a short path of plain letters, like D:\\Phantasmagoria. It can be beside your Penumbra or Mare cache, but not inside it.");
        Kit.Muted($"In use: {cache.Root}");
        if (cache.LastProblem is { } problem)
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, problem, Palette.Bad);
        }

        ImGui.SetNextItemWidth(MathF.Max(Kit.Scaled(160f), ImGui.GetContentRegionAvail().X - Kit.IconTextButtonWidth(FontAwesomeIcon.FolderOpen, "Browse…") - ImGui.GetStyle().ItemSpacing.X));
        ImGui.InputText("##cache-folder", ref typed, LongestTyped);
        ImGui.SameLine();
        if (Kit.IconTextButton(FontAwesomeIcon.FolderOpen, "Browse…"))
        {
            dialogs.OpenFolderDialog("Choose where the service keeps its downloads", (chosen, path) => typed = chosen ? path : typed, Directory.Exists(typed) ? typed : null);
        }

        var isInUse = string.Equals(Path.TrimEndingDirectorySeparator(typed), Path.TrimEndingDirectorySeparator(cache.Root), StringComparison.OrdinalIgnoreCase);
        var whyNot = LoadingChoices.WhyNot(typed) ?? (isInUse && cache.Choices.MovingTo is null ? "That's the folder in use already." : null);
        if (Kit.Button("Use this folder", "What's kept now moves there the next time the plugin loads.", whyNot))
        {
            cache.Change(cache.Choices with { MovingTo = isInUse ? null : typed });
        }

        if (cache.Choices.MovingTo is { } moving)
        {
            ImGui.SameLine();
            if (Kit.Button("Keep the current folder"))
            {
                cache.Change(cache.Choices with { MovingTo = null });
                typed = cache.Root;
            }

            Kit.Notice(FontAwesomeIcon.InfoCircle, $"Moves to {moving} when the plugin next loads.", Palette.Accent);
        }

        dialogs.Draw();
    }
}
