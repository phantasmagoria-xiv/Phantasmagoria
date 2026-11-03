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

// What people share in the workshop, browsed as the website does. A picture or model is used at the venue here by
// subscribing it, and then placed from Pictures or Models; a prefab joins Prefabs and a scene opens under Share codes.
// Lantern's answers come back to the frame, where the scene and the panels are changed.
internal sealed class WorkshopPanel(
    LanternLink lantern,
    WorkshopCache workshop,
    WorkshopPreviews previews,
    Func<SharedStage?> venueHere,
    Func<bool> adultChosen,
    Action<WorkshopListing, byte[]> takePrefab,
    Action<WorkshopListing, byte[]> openScene,
    Action<string> openOnTheWebsite) : IStudioPanel
{
    private const float PictureSide = 56f;

    private readonly WorkshopBrowsing browsing = new(lantern);
    private readonly ConcurrentQueue<Action> answered = new();

    // What this panel changed, until the venue's subscriptions are asked for again and agree.
    private readonly Dictionary<Guid, bool> told = [];
    private Guid? toldFor;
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

        ForgetWhatTheVenueAgreesWith();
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

        using (var tab = ImRaii.TabItem("Used at this venue"))
        {
            if (tab)
            {
                DrawSubscribed();
            }
        }
    }

    private void ForgetWhatTheVenueAgreesWith()
    {
        var venue = venueHere()?.VenueId;
        if (venue != toldFor)
        {
            (toldFor, outcome) = (venue, null);
            told.Clear();
        }

        foreach (var (item, subscribed) in told.ToArray())
        {
            if (workshop.Venue == venue && workshop.Subscribes(item) == subscribed)
            {
                told.Remove(item);
            }
        }
    }

    private bool Subscribes(Guid item) => told.TryGetValue(item, out var subscribed) ? subscribed : workshop.Subscribes(item);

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

        var here = venueHere();
        if (here is not null && Subscribes(item.Id))
        {
            ImGui.AlignTextToFramePadding();
            Kit.Icon(FontAwesomeIcon.Check, Palette.Good);
            ImGui.SameLine();
            ImGui.TextColored(Palette.Good, $"Used at {here.VenueName}");
            ImGui.SameLine();
            DrawUnsubscribe(here, item.Id, item.Name);
            return;
        }

        var place = item.Kind == WorkshopKinds.Model ? "Models" : "Pictures";
        var tip = here is null
            ? "Subscribes the venue to it, so its hosts can place it and guests see it there."
            : $"Subscribes {here.VenueName} to it, so its hosts can place it from {place} and guests see it there. A new version reaches the venue by itself.";
        if (Kit.IconTextButton(FontAwesomeIcon.Plus, "Use at this venue", tip, WhyNotChange(here)) && here is not null)
        {
            Change(here, item.Id, item.Name, item.Kind, subscribe: true);
        }
    }

    private void DrawUnsubscribe(SharedStage here, Guid item, string name)
    {
        var question = $"Stop using {name} at {here.VenueName}? Scenes that place it stop showing it. You can use it again from the workshop while it's listed.";
        if (Confirm.Button("Stop using it", question, "Stop using it", "Unsubscribes the venue from it.", WhyNotChange(here)))
        {
            Change(here, item, name, string.Empty, subscribe: false);
        }
    }

    // Only the venue's owner and its projectionists choose what it takes from the workshop.
    private string? WhyNotChange(SharedStage? here) =>
        here is null ? "Stand in a venue you host to use it there."
        : lantern.Me?.Troupes.FirstOrDefault(troupe => troupe.TroupeId == here.TroupeId) is not { MayRegisterVenues: true } ? "Only the venue's owner and projectionists can choose what it uses."
        : changing ? "Sending…"
        : null;

    private void DrawSubscribed()
    {
        if (venueHere() is not { } here)
        {
            Kit.EmptyState(FontAwesomeIcon.MapMarkerAlt, "Stand in one of your group's venues", "What a venue takes from the workshop shows up here when you're in it.");
            return;
        }

        var items = workshop.Venue == here.VenueId ? workshop.Shelf.Items.Where(item => told.GetValueOrDefault(item.Id, true)).ToList() : [];
        if (items.Count == 0)
        {
            Kit.EmptyState(FontAwesomeIcon.Store, "No subscriptions yet", "Find a picture or model under Browse and use it at this venue.");
            DrawOutcome();
            return;
        }

        Kit.MutedWrapped($"Pictures and models {here.VenueName} subscribes to. Each one shows its newest version; place them from Pictures and Models.");
        DrawOutcome();
        using var list = ImRaii.Child("workshop-subscribed", Vector2.Zero, true);
        if (!list)
        {
            return;
        }

        var adult = adultChosen();
        foreach (var item in items)
        {
            using var id = ImRaii.PushId(item.Id.ToString());
            var painted = (!item.Adult || adult) && (!item.IsModel || item.Picture is not null);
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
                DrawUnsubscribe(here, item.Id, item.Name);
            }

            ImGui.Separator();
        }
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

    private void Change(SharedStage venue, Guid item, string name, string kind, bool subscribe)
    {
        (changing, outcome) = (true, null);
        lantern.DoQuietly(async (client, cancellation) =>
        {
            try
            {
                await (subscribe ? client.SubscribeAsync(venue.VenueId, item, cancellation) : client.UnsubscribeAsync(venue.VenueId, item, cancellation));
                answered.Enqueue(() =>
                {
                    if (toldFor == venue.VenueId)
                    {
                        told[item] = subscribe;
                    }

                    workshop.Refresh();
                    browsing.AskAgain();
                    (outcome, outcomeIsBad) = subscribe
                        ? ($"{venue.VenueName} uses {name} now. Place it from {(kind == WorkshopKinds.Model ? "Models" : "Pictures")}.", false)
                        : ($"{venue.VenueName} no longer uses {name}.", false);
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
