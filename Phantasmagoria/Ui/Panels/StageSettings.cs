using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// A stage's own settings: its name, who sees it, its listing in the directory, and renewing or removing it. Drawn in the
// Stages panel for the stage chosen there, and in the Inspector for the stage being worked on. A group's owners and
// projectionists change them. Its members only see them.
internal sealed class StageSettings(Workbench bench, StagesLink stages, AnchorLink anchors, StagePlaces places)
{
    private (Guid Id, string Name)? nameFor;
    private (Guid Id, VenueListing? Listing)? listingFor;
    private string name = string.Empty;
    private string listing = string.Empty;
    private bool listed;
    private (Guid Id, string Said)? mapSaid;

    // The stage the Studio is on now, when it's one of the player's groups'. Null in a house no group of theirs registered.
    public Guid? Here => bench.Shared() is { Access: VenueAccess.Member } shared ? shared.VenueId : null;

    // In the Inspector: the stage being worked on.
    public void DrawHere()
    {
        stages.Follow();
        if (Here is not { } here)
        {
            return;
        }

        if (stages.EntryOf(here) is { } entry)
        {
            Draw(entry, showsSize: false);
        }
        else
        {
            Kit.Muted(stages.WhyNot ?? (stages.IsLoading || !stages.HasAsked ? "Asking Lantern…" : "Not one of your stages."));
        }
    }

    // The Inspector says an anchor's size beside where it's resized, so it's left out here.
    public void Draw(StageEntry entry, bool showsSize = true)
    {
        using var id = ImRaii.PushId(entry.Id.ToString());
        Follow(entry);
        stages.WantDetail(entry.Id);
        var detail = stages.DetailOf(entry.Id);
        var standing = StagePhrases.Standing(entry);
        using (var grid = new PropertyGrid("stage"))
        {
            if (grid.Shown)
            {
                DrawName(entry);
                PropertyGrid.Row("Shown to");
                ImGui.AlignTextToFramePadding();
                Kit.Pill(standing.Text, InkOf(standing.Tone), Palette.Faded(InkOf(standing.Tone), 0.15f), SaysWhyBeneath(standing) ? null : standing.Why);
                if (entry.Manages)
                {
                    ImGui.SameLine();
                    DrawShowTo(entry);
                }

                PropertyGrid.Row("Whose");
                ImGui.AlignTextToFramePadding();
                ImGui.TextWrapped(entry.Group.IsOwnHouse ? "Yours and your pairs'" : entry.Group.Name);
                DrawWhere(entry);
                if (entry.Anchor is { } anchor)
                {
                    DrawAnchor(entry, anchor, showsSize);
                }
                else if (entry.House is { } house)
                {
                    PropertyGrid.Row("Claim", "Only the claim holder can make it public.");
                    ImGui.TextWrapped(StagePhrases.Claim(house));
                }
            }
        }

        // Said under the buttons that asked, not past the listing where it may be out of sight.
        DrawWhatLanternSaid();
        if (SaysWhyBeneath(standing))
        {
            Kit.MutedWrapped(standing.Why!);
        }

        ImGui.Spacing();
        DrawListing(entry, detail);
        if (!entry.Manages)
        {
            Kit.MutedWrapped("Only owners and projectionists can change it.");
            return;
        }

        ImGui.Spacing();
        DrawRenewAndRemove(entry);
    }

    // What's typed is kept until the stage or what Lantern says of it changes.
    private void Follow(StageEntry entry)
    {
        if (nameFor != (entry.Id, entry.Name))
        {
            (nameFor, name) = ((entry.Id, entry.Name), entry.Name);
        }

        var known = stages.DetailOf(entry.Id)?.Listing;
        if (listingFor is not { } held || held.Id != entry.Id || held.Listing != known)
        {
            listingFor = (entry.Id, known);
            (listed, listing) = (known?.Listed ?? false, known?.Text ?? string.Empty);
        }
    }

    private void DrawName(StageEntry entry)
    {
        PropertyGrid.Row("Name", "Shown on the Playbill and in the directory.");
        if (!entry.Manages)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextWrapped(entry.Name);
            return;
        }

        var label = "Rename";
        var beside = Kit.FieldBeside(Kit.ButtonWidth(label) + ImGui.GetStyle().ItemSpacing.X);
        ImGui.InputTextWithHint("##name", "Stage name", ref name, StagePhrases.LongestName * 4);
        Kit.BesideOrBelow(beside);
        var whyNot = name.Trim() == entry.Name ? "Type a new name first." : StagePhrases.WhyNotName(name) ?? WhyBusy();
        if (Kit.Button(label, null, whyNot))
        {
            stages.Rename(entry, name);
        }
    }

    private void DrawShowTo(StageEntry entry)
    {
        var tip = entry.IsPublic
            ? entry.IsPersonal ? "Only you and your pairs." : $"Only {entry.Group.Name}."
            : entry.IsAnchor
                ? "Everyone with the plugin is asked to join."
                : "Everyone with the plugin is asked to join. Needs the claim and a Lodestone-verified character.";
        if (Kit.Button(entry.IsPublic ? "Make it private" : "Make it public", tip, WhyBusy()))
        {
            stages.ShowToEveryone(entry, !entry.IsPublic);
        }
    }

    private void DrawWhere(StageEntry entry)
    {
        PropertyGrid.Row("Where");
        if (Kit.IconButton(FontAwesomeIcon.MapMarkedAlt, "Show on map", places.WhyNoMap(entry)))
        {
            var said = places.ShowOnMap(entry);
            mapSaid = said is null ? null : (entry.Id, said);
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextWrapped(places.Where(entry));

        if (mapSaid is { } map && map.Id == entry.Id)
        {
            Kit.MutedWrapped(map.Said);
        }
    }

    private void DrawAnchor(StageEntry entry, AnchorView anchor, bool showsSize)
    {
        if (showsSize && anchor.Footprint is { } footprint)
        {
            PropertyGrid.Row("Size");
            ImGui.TextWrapped(StagePhrases.Describe(footprint));
            Kit.Tip(StagePhrases.Holds(footprint.Size));
        }

        if (StagePhrases.Lapse(anchor, DateTimeOffset.UtcNow) is { } lapse)
        {
            PropertyGrid.Row("Lapses");
            ImGui.TextWrapped(lapse);
        }

        if (entry.Manages && anchors.Groups.TryGetValue(entry.Group.TroupeId, out var group))
        {
            PropertyGrid.Row("Anchors left", "Free slots by size.");
            ImGui.TextWrapped(StagePhrases.SlotsLeft(group.Slots));
        }
    }

    // A personal stage is never listed, so there is nothing to choose.
    private void DrawListing(StageEntry entry, VenueDetail? detail)
    {
        if (entry.IsPersonal)
        {
            return;
        }

        Kit.Heading("Listing");
        if (detail is null)
        {
            Kit.Muted("Asking Lantern…");
            return;
        }

        var shown = detail.Listing;
        Kit.MutedWrapped(shown.InTheDirectory ? "In the directory and the Playbill." : shown.Listed ? "Listed once it's public." : "Not in the directory.");
        if (!entry.Manages)
        {
            if (shown.Text.Length > 0)
            {
                ImGui.TextWrapped(shown.Text);
            }

            return;
        }

        ImGui.Checkbox("List in directory", ref listed);
        Kit.Tip("Only public stages are listed.");
        ImGui.InputTextMultiline("##listing", ref listing, StagePhrases.LongestListing * 4, new Vector2(-float.Epsilon, ImGui.GetTextLineHeight() * 4.5f));
        Kit.Muted($"{listing.Trim().Length} of {StagePhrases.LongestListing}");
        var unchanged = listed == shown.Listed && listing.Trim() == shown.Text;
        if (Kit.Button("Save listing", null, unchanged ? "Change the listing first." : StagePhrases.WhyNotListing(listing) ?? WhyBusy()))
        {
            stages.List(entry, listed, listing);
        }
    }

    private void DrawRenewAndRemove(StageEntry entry)
    {
        if (entry.Anchor is { ExpiresAtMs: not null })
        {
            if (Kit.Button("Renew", "Keep it standing longer.", WhyBusy()))
            {
                stages.Renew(entry);
            }

            ImGui.SameLine();
        }

        var (label, question) = entry.IsAnchor
            ? ("Remove the anchor", $"Remove {entry.Name} and its stage for everyone? Your copy of the scene stays.")
            : ("Remove the venue", $"Take {entry.Name} and what's published off Lantern? The house and your copy of the scene stay.");
        if (Confirm.Button(label, question, "Remove it", whyNot: WhyBusy()))
        {
            stages.Remove(entry);
        }
    }

    private void DrawWhatLanternSaid()
    {
        if (stages.IsAsking)
        {
            Kit.Muted("Asking Lantern…");
        }
        else if (stages.Notice is { } notice)
        {
            Kit.Notice(stages.NoticeIsBad ? FontAwesomeIcon.ExclamationTriangle : FontAwesomeIcon.CheckCircle, notice, stages.NoticeIsBad ? Palette.Caution : Palette.Accent);
        }
    }

    // Public and private say all there is in the pill. Anything else says why beneath it.
    private static bool SaysWhyBeneath(StageStanding standing) => standing is { Why: not null, Tone: StandingTone.Caution or StandingTone.Bad };

    private string? WhyBusy() => stages.IsBusy ? "Waiting for Lantern." : null;

    public static Vector4 InkOf(StandingTone tone) => tone switch
    {
        StandingTone.Good => Palette.Good,
        StandingTone.Caution => Palette.Caution,
        StandingTone.Bad => Palette.Bad,
        _ => Palette.Muted,
    };
}
