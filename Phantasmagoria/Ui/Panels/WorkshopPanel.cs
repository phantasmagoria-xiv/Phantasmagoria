using System.Collections.Concurrent;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// What people share in the workshop, browsed as the website does. A picture or model is saved to the player's own shelf
// or to the group's, and placed from Pictures or Models on any stage. Placing one from here saves it to the player's shelf
// first. A prefab joins Prefabs and a scene opens under Share codes. Lantern's answers come back to the frame, where the
// scene and the panels are changed.
internal sealed class WorkshopPanel(
    LanternLink lantern,
    WorkshopCache workshop,
    WorkshopPreviews previews,
    Func<SharedStage?> venueHere,
    Func<bool> adultChosen,
    Action<WorkshopListing, byte[]> takePrefab,
    Action<WorkshopListing, byte[]> openScene,
    Action<WorkshopItem> place,
    Action<string> openOnTheWebsite) : IStudioPanel
{
    private const float PictureSide = 56f;

    // The player's own shelf, among the groups' shelves this panel changed.
    private static readonly Guid MyShelf = Guid.Empty;

    private readonly WorkshopBrowsing browsing = new(lantern);
    private readonly ConcurrentQueue<Action> answered = new();

    // What this panel changed on which shelf, until the shelves are asked for again and agree.
    private readonly Dictionary<(Guid Shelf, Guid Item), bool> told = [];
    private volatile bool changing;
    private volatile bool fetching;
    private string? outcome;
    private bool outcomeIsBad;
    private (bool Known, bool? Shows) accountShows;

    public string Title => "Workshop";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Store;

    public PanelHome Home => PanelHome.Below;

    public void Draw()
    {
        while (answered.TryDequeue(out var answer))
        {
            answer();
        }

        if (lantern.State != LinkState.Linked)
        {
            Kit.EmptyState(FontAwesomeIcon.Link, "Link this device to Lantern", "Link it in Settings to browse the workshop.");
            return;
        }

        ForgetWhatTheShelvesAgreeWith();
        using var tabs = ImRaii.TabBar("workshop-tabs");
        if (!tabs)
        {
            return;
        }

        using (var tab = ImRaii.TabItem("Browse"))
        {
            if (tab)
            {
                DrawBrowsing();
            }
        }

        using (var tab = ImRaii.TabItem("Shelves"))
        {
            if (tab)
            {
                DrawShelves();
            }
        }
    }

    private void ForgetWhatTheShelvesAgreeWith()
    {
        foreach (var ((shelf, item), saved) in told.ToArray())
        {
            var agrees = shelf == MyShelf ? workshop.OnMyShelf(item) == saved : workshop.GroupAsked == shelf && workshop.OnGroupShelf(item) == saved;
            if (agrees)
            {
                told.Remove((shelf, item));
            }
        }
    }

    private bool OnMyShelf(Guid item) => told.TryGetValue((MyShelf, item), out var saved) ? saved : workshop.OnMyShelf(item);

    private bool OnGroupShelf(Guid troupe, Guid item) =>
        told.TryGetValue((troupe, item), out var saved) ? saved : workshop.GroupAsked == troupe && workshop.OnGroupShelf(item);

    // The venue here when the player belongs to its group, whose shelf they read.
    private SharedStage? GroupHere() => venueHere() is { Access: VenueAccess.Member } here && here.TroupeId != Guid.Empty ? here : null;

    private void DrawBrowsing()
    {
        // Lantern leaves adult content out by the account's own choice, so a change to it changes what a search finds.
        var shows = lantern.Me?.Adulthood?.ShowsAdult;
        if (accountShows != (true, shows))
        {
            accountShows = (true, shows);
            browsing.AskAgain();
        }

        browsing.Follow();
        browsing.DrawSearch("Search the workshop");
        browsing.DrawKinds();
        browsing.DrawTags();
        DrawAdultChoices();
        if (!browsing.DrawStatus() || browsing.Found is not { } found)
        {
            DrawOutcome();
            DrawWebsiteLink();
            return;
        }

        DrawOutcome();
        var adult = adultChosen();
        var shown = found.Items.Where(item => adult || !item.Adult).ToList();
        using (var list = ImRaii.Child("workshop-found", new Vector2(0f, -ImGui.GetFrameHeightWithSpacing()), true))
        {
            if (list)
            {
                if (browsing.TakeArrival())
                {
                    ImGui.SetScrollY(0f);
                }

                foreach (var item in shown)
                {
                    DrawListing(item);
                }

                if (shown.Count < found.Items.Count)
                {
                    var left = found.Items.Count - shown.Count;
                    Kit.MutedWrapped($"{Counted.Of(left, "adult item")} hidden: Display Adult Content is off.");
                }

                browsing.DrawPaging();
            }
        }

        DrawWebsiteLink();
    }

    // The plugin's Adult content choice and the account's workshop choice should agree. When they don't, the plugin's is offered to the account.
    private void DrawAdultChoices()
    {
        if (lantern.Me is not { IsAdult: true, Adulthood: { } adulthood })
        {
            return;
        }

        var adult = adultChosen();
        if (adulthood.ShowsAdult == adult)
        {
            return;
        }

        Kit.Notice(
            FontAwesomeIcon.InfoCircle,
            adult
                ? "Adult content is on here but hidden by your account."
                : "Your account shows adult content, but it's off here.",
            Palette.Caution);
        if (Kit.Button(adult ? "Show on account too" : "Hide on account too", "Matches the account's website setting to this one."))
        {
            lantern.ShowAdult(adult);
        }
    }

    private void DrawListing(WorkshopListing item)
    {
        using var id = ImRaii.PushId(item.Id.ToString());
        DrawPicture(item.Id, item.Current, item.Kind, item.HasPicture, item.Frames, item.Columns);
        ImGui.SameLine();
        using (ImRaii.Group())
        {
            ImGui.TextUnformatted(item.Name);
            if (item.Adult)
            {
                ImGui.SameLine();
                ImGui.TextColored(Palette.Caution, "Adult");
            }

            Kit.Muted($"by {item.Creator} · {WorkshopWords.Describe(item)} · updated {Pair.Age(item.UpdatedSecondsAgo)}");
            if (item.Description.Length > 0)
            {
                ImGui.TextColored(Palette.Muted, Kit.Fitted(item.Description.ReplaceLineEndings(" "), ImGui.GetContentRegionAvail().X));
                Kit.Tip(item.Description);
            }

            browsing.DrawTagsOf(item.Tags);
            DrawAction(item);
        }

        ImGui.Separator();
    }

    private void DrawAction(WorkshopListing item)
    {
        switch (item.Kind)
        {
            case WorkshopKinds.Prefab:
                if (Kit.IconTextButton(FontAwesomeIcon.Plus, "Add to my prefabs", null, fetching ? "Fetching…" : null))
                {
                    Fetch(item);
                }

                return;
            case WorkshopKinds.Scene:
                if (Kit.IconTextButton(FontAwesomeIcon.FolderOpen, "Open", "Opens under Share codes, to replace or join this scene.", fetching ? "Fetching…" : null))
                {
                    Fetch(item);
                }

                return;
        }

        var shaped = new WorkshopItem(item.Id, item.Kind, item.Name, item.Adult, item.Current, item.Versions ?? [item.Current], item.Width, item.Height, item.Frames, item.Triangles, item.Picture, item.Columns);
        DrawShelfActions(shaped);
    }

    // Place, and save to either shelf or take off it, for a picture or model.
    private void DrawShelfActions(WorkshopItem item)
    {
        var where = item.IsModel ? "Models" : "Pictures";
        var mine = OnMyShelf(item.Id);
        var sending = changing ? "Sending…" : null;
        if (Kit.IconTextButton(FontAwesomeIcon.MousePointer, "Place", $"Opens it in {where}.{(mine ? string.Empty : " Also saves it to your shelf.")}", sending))
        {
            if (!mine)
            {
                Change(MyShelf, item, string.Empty, save: true, quietly: true);
            }

            place(item);
        }

        var myLabel = mine ? "On my shelf" : "Save to my shelf";
        Kit.NextInRow(Kit.IconTextButtonWidth(FontAwesomeIcon.Check, myLabel));
        if (mine
            ? Kit.IconTextButton(FontAwesomeIcon.Check, myLabel, "Click to take it off. Scenes using it keep it.", sending, Palette.Good)
            : Kit.IconTextButton(FontAwesomeIcon.Plus, myLabel, $"Offered in {where} on any stage you edit.", sending))
        {
            Change(MyShelf, item, string.Empty, save: !mine);
        }

        var here = venueHere();
        var group = GroupHere();
        var theirs = group is not null && OnGroupShelf(group.TroupeId, item.Id);
        var groupLabel = theirs ? "On the group's shelf" : "Save to the group's shelf";
        Kit.NextInRow(Kit.IconTextButtonWidth(FontAwesomeIcon.Check, groupLabel));
        var whyNot = WhyNotChangeTheGroupsShelf(here);
        if (theirs
            ? Kit.IconTextButton(FontAwesomeIcon.Check, groupLabel, $"On {group!.TroupeName}'s shelf. Click to take it off. Scenes using it keep it.", whyNot, Palette.Good)
            : Kit.IconTextButton(FontAwesomeIcon.Plus, groupLabel, group is null ? "For every editor of the group whose venue you're in." : $"Offered in {where} to every editor of {group.TroupeName}.", whyNot))
        {
            if (group is not null)
            {
                Change(group.TroupeId, item, group.TroupeName, save: !theirs);
            }
        }
    }

    // Only a group's owner and its projectionists change what is on its shelf.
    private string? WhyNotChangeTheGroupsShelf(SharedStage? here) =>
        here is null || here.TroupeId == Guid.Empty ? "Stand in one of your group's venues."
        : here.Access != VenueAccess.Member ? $"Only {here.TroupeName}'s owner and projectionists change its shelf."
        : lantern.Me?.Troupes.FirstOrDefault(troupe => troupe.TroupeId == here.TroupeId) is not { MayRegisterVenues: true } ? $"Only {here.TroupeName}'s owner and projectionists change its shelf."
        : changing ? "Sending…"
        : null;

    private void DrawShelves()
    {
        DrawOutcome();
        using var list = ImRaii.Child("workshop-shelves", Vector2.Zero, true);
        if (!list)
        {
            return;
        }

        Kit.Heading("My shelf");
        var mine = workshop.MyShelf.Where(item => told.GetValueOrDefault((MyShelf, item.Id), true)).ToList();
        Kit.MutedWrapped(mine.Count == 0
            ? "Empty. Save pictures and models under Browse."
            : "Offered in Pictures and Models on any stage you edit.");
        foreach (var item in mine)
        {
            DrawShelved(item, MyShelf, string.Empty, null);
        }

        ImGui.Spacing();
        if (GroupHere() is not { } group)
        {
            Kit.Heading("The group's shelf");
            Kit.MutedWrapped("Stand in one of your group's venues to see it.");
            return;
        }

        Kit.Heading($"{group.TroupeName}'s shelf");
        var whyNot = WhyNotChangeTheGroupsShelf(group);
        var held = workshop.GroupAsked == group.TroupeId ? workshop.GroupShelf.Where(item => told.GetValueOrDefault((group.TroupeId, item.Id), true)).ToList() : [];
        Kit.MutedWrapped(held.Count > 0 ? "Offered in Pictures and Models to the group's editors."
            : whyNot is null ? "Empty. Save pictures and models to it under Browse."
            : "Empty.");
        foreach (var item in held)
        {
            DrawShelved(item, group.TroupeId, group.TroupeName, whyNot);
        }
    }

    private void DrawShelved(WorkshopItem item, Guid shelf, string groupName, string? whyNot)
    {
        using var id = ImRaii.PushId($"{shelf}-{item.Id}");
        var painted = (!item.Adult || adultChosen()) && (!item.IsModel || item.Picture is not null);
        DrawPicture(item.Id, item.Current, item.Kind, painted, item.Frames, item.Columns);
        ImGui.SameLine();
        using (ImRaii.Group())
        {
            ImGui.TextUnformatted(item.Name);
            if (item.Adult)
            {
                ImGui.SameLine();
                ImGui.TextColored(Palette.Caution, "Adult");
            }

            var shape = new WorkshopListing(item.Id, item.Kind, item.Name, string.Empty, string.Empty, false, [], Width: item.Width, Height: item.Height, Frames: item.Frames, Triangles: item.Triangles);
            Kit.Muted(item.Versions.Count > 1 ? $"{WorkshopWords.Shape(shape)} · version {item.Versions.Count}" : WorkshopWords.Shape(shape));
            if (Kit.IconTextButton(FontAwesomeIcon.MousePointer, "Place", $"Opens it in {(item.IsModel ? "Models" : "Pictures")}.", changing ? "Sending…" : null))
            {
                if (!OnMyShelf(item.Id))
                {
                    Change(MyShelf, item, string.Empty, save: true, quietly: true);
                }

                place(item);
            }

            ImGui.SameLine();
            var whose = shelf == MyShelf ? "your shelf" : $"{groupName}'s shelf";
            var question = $"Take {item.Name} off {whose}? Scenes using it keep it.";
            if (Confirm.Button("Take it off", question, "Take it off", null, whyNot ?? (changing ? "Sending…" : null)))
            {
                Change(shelf, item, groupName, save: false);
            }
        }

        ImGui.Separator();
    }

    // The picture's first frame, or the picture that paints a model, fitted in a square. An icon until it has arrived.
    private void DrawPicture(Guid item, string current, string kind, bool painted, int frames, int? columns)
    {
        var side = Kit.Scaled(PictureSide);
        var start = ImGui.GetCursorPos();
        if (painted && previews.Of(item, current) is { } wrap)
        {
            var (u0, v0, u1, v1) = kind == WorkshopKinds.Picture && frames > 1 ? new PictureSheet(frames, Math.Max(1, columns ?? 1), []).Corners(0) : (0f, 0f, 1f, 1f);
            var frame = wrap.Size * new Vector2(u1 - u0, v1 - v0);
            var fitted = frame * MathF.Min(side / MathF.Max(1f, frame.X), side / MathF.Max(1f, frame.Y));
            ImGui.SetCursorPos(start + ((new Vector2(side) - fitted) / 2f));
            ImGui.Image(wrap.Handle, fitted, new Vector2(u0, v0), new Vector2(u1, v1));
        }
        else
        {
            var icon = kind switch
            {
                WorkshopKinds.Model => FontAwesomeIcon.Cube,
                WorkshopKinds.Prefab => FontAwesomeIcon.Cubes,
                WorkshopKinds.Scene => FontAwesomeIcon.Home,
                _ => FontAwesomeIcon.Image,
            };
            ImGui.SetCursorPos(start + new Vector2((side - Kit.IconWidth(icon)) / 2f, (side - ImGui.GetTextLineHeight()) / 2f));
            Kit.Icon(icon, Palette.Muted);
        }

        ImGui.SetCursorPos(start);
        ImGui.Dummy(new Vector2(side));
    }

    private void DrawOutcome()
    {
        if (outcome is not null)
        {
            Kit.Notice(outcomeIsBad ? FontAwesomeIcon.ExclamationTriangle : FontAwesomeIcon.CheckCircle, outcome, outcomeIsBad ? Palette.Caution : Palette.Accent);
        }
    }

    private void DrawWebsiteLink()
    {
        if (Kit.IconTextButton(FontAwesomeIcon.ExternalLinkAlt, "Share your own on the website", "Opens the website's Workshop page."))
        {
            openOnTheWebsite("workshop/mine");
        }
    }

    // The player's own shelf is MyShelf. Any other is the group's of that id.
    private void Change(Guid shelf, WorkshopItem item, string groupName, bool save, bool quietly = false)
    {
        (changing, outcome) = (true, null);
        lantern.DoQuietly(async (client, cancellation) =>
        {
            try
            {
                await (shelf == MyShelf
                    ? save ? client.SaveToMyShelfAsync(item.Id, cancellation) : client.RemoveFromMyShelfAsync(item.Id, cancellation)
                    : save ? client.SaveToGroupShelfAsync(shelf, item.Id, cancellation) : client.RemoveFromGroupShelfAsync(shelf, item.Id, cancellation));
                answered.Enqueue(() =>
                {
                    told[(shelf, item.Id)] = save;
                    workshop.Refresh();
                    browsing.AskAgain();
                    if (quietly)
                    {
                        return;
                    }

                    var whose = shelf == MyShelf ? "your shelf" : $"{groupName}'s shelf";
                    (outcome, outcomeIsBad) = save
                        ? ($"{item.Name} is on {whose}.", false)
                        : ($"{item.Name} is off {whose}.", false);
                });
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                Tell("Not changed: Lantern timed out. Try again.");
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                Tell($"Not changed: {failure.Message}");
            }
            finally
            {
                changing = false;
            }
        });
    }

    // A prefab or scene is taken on the frame, where the panels that keep them change.
    private void Fetch(WorkshopListing item)
    {
        (fetching, outcome) = (true, null);
        lantern.DoQuietly(async (client, cancellation) =>
        {
            try
            {
                var document = await client.FetchLayoutAsync(item.Id, cancellation);
                answered.Enqueue(() =>
                {
                    if (item.Kind == WorkshopKinds.Prefab)
                    {
                        takePrefab(item, document);
                        return;
                    }

                    openScene(item, document);
                    (outcome, outcomeIsBad) = ($"Opened {item.Name} under Share codes.", false);
                });
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                Tell($"Couldn't fetch {item.Name}: Lantern timed out.");
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                Tell($"Couldn't fetch {item.Name}: {failure.Message}");
            }
            finally
            {
                fetching = false;
            }
        });
    }

    // Said on the frame, where the panel reads it.
    private void Tell(string whyNot) => answered.Enqueue(() => (outcome, outcomeIsBad) = (whyNot, true));
}
