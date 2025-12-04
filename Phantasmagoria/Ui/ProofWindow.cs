using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace Phantasmagoria.Ui;

internal sealed class ProofWindow : Window
{
    private readonly IReadOnlyList<IProofSection> sections;

    public ProofWindow(params IProofSection[] sections)
        : base("Phantasmagoria — proof")
    {
        this.sections = sections;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(460, 420) };
    }

    public override void Draw()
    {
        foreach (var section in sections)
        {
            if (ImGui.CollapsingHeader(section.Title, ImGuiTreeNodeFlags.DefaultOpen))
            {
                section.Draw();
            }
        }
    }
}
