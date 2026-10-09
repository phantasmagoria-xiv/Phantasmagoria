using System.Numerics;
using Phantasmagoria.Core.Studio;

namespace Phantasmagoria.Ui.Studio.Shells;

// One layout of the Studio. Both draw the same panels through the panel host. A layout only says where they stand.
internal interface IStudioShell
{
    Shell Kind { get; }

    // Whether one of the layout's own windows has ImGui's focus.
    bool HasFocus { get; }

    // May the Studio's keys be heard this frame? The classic window answers with its focus. World-first is engaged while it is open.
    bool IsEngaged { get; }

    // Where something that belongs to the Studio, like the macro maker, should open. Null for the middle of the game's view.
    Vector2? Centre { get; }

    // Whether the command box had somewhere to open in this frame.
    bool WasDrawnThisFrame { get; }

    // Every frame the Studio is open and this layout is in force.
    void Draw();

    // A panel was asked for from elsewhere: bring its tab or its window forward.
    void Show(string panel);
}
