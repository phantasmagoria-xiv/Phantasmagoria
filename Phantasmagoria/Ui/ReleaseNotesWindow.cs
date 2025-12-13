using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;

namespace Phantasmagoria.Ui;

// What changed in each version. It opens by itself once after an update and stays away once closed.
internal sealed class ReleaseNotesWindow : Window
{
    private static readonly Vector4 Highlight = new(0.45f, 0.85f, 0.95f, 1f);
    private static readonly Vector4 Important = new(1f, 0.45f, 0.4f, 1f);

    private readonly string seenPath;
    private readonly IPluginLog log;

    public ReleaseNotesWindow(string seenPath, IPluginLog log)
        : base("Phantasmagoria — release notes###phantasmagoria-release-notes")
    {
        this.seenPath = seenPath;
        this.log = log;
        Size = new Vector2(480, 420);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(360, 240) };
        IsOpen = LastSeen() != ReleaseNotes.Latest;
    }

    public override void OnClose()
    {
        try
        {
            File.WriteAllText(seenPath, ReleaseNotes.Latest);
        }
        catch (IOException failure)
        {
            log.Warning(failure, "Could not remember which release notes were read");
        }
    }

    public override void Draw()
    {
        foreach (var release in ReleaseNotes.All)
        {
            var newest = release.Version == ReleaseNotes.Latest;
            if (!ImGui.CollapsingHeader($"Version {release.Version}", newest ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None))
            {
                continue;
            }

            foreach (var note in release.Notes)
            {
                ImGui.Indent(ImGui.GetStyle().IndentSpacing * note.Level + 1f);
                ImGui.Bullet();
                ImGui.SameLine();
                if (note.Kind == NoteKind.Entry)
                {
                    ImGui.TextWrapped(note.Text);
                }
                else
                {
                    ImGui.PushStyleColor(ImGuiCol.Text, note.Kind == NoteKind.Important ? Important : Highlight);
                    ImGui.TextWrapped(note.Text);
                    ImGui.PopStyleColor();
                }

                ImGui.Unindent(ImGui.GetStyle().IndentSpacing * note.Level + 1f);
            }
        }
    }

    private string? LastSeen()
    {
        try
        {
            return File.Exists(seenPath) ? File.ReadAllText(seenPath).Trim() : null;
        }
        catch (IOException)
        {
            return null;
        }
    }
}
