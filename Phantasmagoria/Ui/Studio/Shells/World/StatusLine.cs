using System.Numerics;
using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Studio.Chrome;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells.World;

// The status row as one quiet line at the bottom right: a small gauge for each budget and the flash limiter's shield, with
// the words on hover. What the Studio has to say, and what the service announces, stand above the dock until they pass.
internal sealed class StatusLine(Workbench bench, BudgetGauges budgets, LimiterShield shield, LanternLink lantern, Slots slots)
{
    private const float AnnouncementWidth = 460f;

    private readonly Piece line = new("status", slots, EdgeSlot.BottomRight);
    private readonly Piece said = new("said", slots, EdgeSlot.BottomRight, stepsAside: false, inTheWay: false, fade: FadeKind.Never);
    private readonly Piece announced = new("announced", slots, EdgeSlot.BottomRight, stepsAside: false, inTheWay: false, fade: FadeKind.Never);

    public IReadOnlyList<Piece> Pieces => [line, said, announced];

    // The line stands beside the dock, or above it where the two would meet at their homes. What is said stands over
    // whatever is lowest in the middle.
    public void Draw(Vector2 bottomRight, (Vector2 Min, Vector2 Max) dock, bool theDockIsAtHome, float margin)
    {
        var gauges = budgets.Gauges();
        if (gauges.Length > 0)
        {
            var meetsTheDock = theDockIsAtHome && bottomRight.X - line.Size.X < dock.Max.X + margin;
            using var shown = line.Begin(meetsTheDock ? new Vector2(bottomRight.X, dock.Min.Y - margin) : bottomRight, new Vector2(1f, 1f));
            if (shown)
            {
                budgets.Draw(gauges, [], inWords: false, small: true);
                shield.Draw(inWords: false);
            }
        }

        var above = new Vector2((dock.Min.X + dock.Max.X) / 2f, dock.Min.Y - margin);
        if (bench.Notice is { } notice)
        {
            using var shown = said.Begin(above, new Vector2(0.5f, 1f));
            if (shown)
            {
                ImGui.TextColored(notice.IsBad ? Palette.Bad : Palette.Accent, notice.Text);
            }

            above.Y = said.Rect.Min.Y - margin;
        }

        if (lantern.Announcements.Count > 0)
        {
            using var shown = announced.Begin(above, new Vector2(0.5f, 1f), Kit.Scaled(AnnouncementWidth));
            if (shown)
            {
                AnnouncementBanner.Draw(lantern);
            }
        }
    }
}
