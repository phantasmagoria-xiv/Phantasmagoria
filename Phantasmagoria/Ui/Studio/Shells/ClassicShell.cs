using System.Numerics;
using Phantasmagoria.Core.Studio;

namespace Phantasmagoria.Ui.Studio.Shells;

// The Studio in its window. The window system draws the window, so there is nothing to draw here.
internal sealed class ClassicShell(StudioWindow window, PanelHost host) : IStudioShell
{
    public Shell Kind => Shell.Classic;

    public bool HasFocus => window.HasFocus;

    public bool IsEngaged => HasFocus;

    public Vector2? Centre => window.Centre;

    public bool WasDrawnThisFrame => window.WasDrawnThisFrame;

    public void Draw()
    {
    }

    public void Show(string panel) => host.BringForward(panel);
}
