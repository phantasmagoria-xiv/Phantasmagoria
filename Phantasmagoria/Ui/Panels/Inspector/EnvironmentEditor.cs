using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Environment.Borrowed;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Atmosphere;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// The stage's environment as a host thinks of it: a weather, an hour, and the layers the weather is made of. A weather
// this zone has is the game's own, drawn natively. Any other is borrowed from a zone that has it, as plain values.
internal sealed class EnvironmentEditor(
    Workbench bench,
    EnvironmentBoard board,
    SkyCatalogue skies,
    WeatherCatalogue weathers,
    TimeAndWeatherHooks timeAndWeather,
    BorrowedLooks borrowed,
    WeatherIcons icons,
    LookStore looks)
{
    private const int MostKept = 512;
    private const int NewSwatchesPerFrame = 4;
    private const int SwatchesInARow = 4;
    private const long HereReadEveryMs = 3000;
    private const int LookNameLength = 48;
    private const float NameColumn = 120f;
    private const float WidestBadge = 150f;
    private const string SavePopup = "save-look";
    private const string TakePopup = "take-layer";

    private static readonly (float Hour, Vector4 Colour)[] DayColours =
    [
        (0f, new Vector4(0.06f, 0.07f, 0.18f, 1f)),
        (5f, new Vector4(0.12f, 0.12f, 0.3f, 1f)),
        (6.5f, new Vector4(0.95f, 0.6f, 0.35f, 1f)),
        (9f, new Vector4(0.45f, 0.68f, 0.95f, 1f)),
        (16f, new Vector4(0.45f, 0.68f, 0.95f, 1f)),
        (18.5f, new Vector4(0.95f, 0.45f, 0.3f, 1f)),
        (20f, new Vector4(0.15f, 0.12f, 0.3f, 1f)),
        (24f, new Vector4(0.06f, 0.07f, 0.18f, 1f)),
    ];

    private readonly LayerControls controls = new(skies);
    private readonly LayerSources sources = new();
    private readonly HashSet<LookLayer> unfolded = [];
    private readonly Dictionary<(string File, uint Weather, float Hour), EnvironmentOverride?> samples = [];
    private readonly Dictionary<(BorrowableLook Look, float Hour), IReadOnlyList<Swatch>> swatches = [];
    private readonly Dictionary<WeatherType, SuggestedVersion?> suggestions = [];
    private LookCatalogue? catalogue;
    private IReadOnlyList<WeatherType> types = [];
    private Dictionary<(string File, uint Weather), BorrowableLook> versions = [];
    private IReadOnlyList<WeatherEffectSlot> effectChoices = [];
    private string search = string.Empty;
    private string lookName = string.Empty;
    private int swatchBudget;
    private long hereReadAt = long.MinValue;
    private string? hereFile;
    private string? hereRegion;
    private IReadOnlyList<WeatherEntry> hereWeathers = [];

    private sealed record Pick(string Title, string InForce, uint? WeatherId, WeatherType? Type, BorrowableLook? Version, bool Native, bool Nothing);

    private EnvironmentDesk Desk => board.Desk;

    // Inside a zone, what is left alone is the scene's environment rather than the game's.
    private bool InAZone => board.Zone is not null;

    private float HourNow => (Desk.IsOn(LookGroup.Time) ? Desk.DayTimeSeconds : board.RealDayTimeSeconds) / TimeOfDay.SecondsPerHour;

    private float SwatchHour => MathF.Round(HourNow) % 24f;

    public void Draw()
    {
        if (board.WhyHeld is { } held)
        {
            Kit.Notice(FontAwesomeIcon.Lock, held, Palette.Caution);
            return;
        }

        board.FollowTheScene();
        swatchBudget = NewSwatchesPerFrame;
        ReadTheCatalogue();
        ReadWhereWeAre();

        var whyNoLooks = bench.WhyNoEditing(CapabilityId.EnvironmentOverride);
        var whyNoTime = bench.WhyNoEditing(CapabilityId.TimeAndWeather);
        DrawWeather(whyNoLooks, whyNoTime);
        ImGui.Spacing();
        DrawTime(whyNoTime);
        ImGui.Spacing();
        DrawLayers(whyNoLooks, whyNoLooks ?? bench.WhyNoEditing(CapabilityId.ColourGrade));
        ImGui.Spacing();
        DrawShortcuts(whyNoLooks);
        board.WriteChanges();
    }

    private void ReadTheCatalogue()
    {
        if (borrowed.Catalogue is not { } read || ReferenceEquals(read, catalogue))
        {
            return;
        }

        catalogue = read;
        types = WeatherTypes.Of(read);
        versions = read.Looks.DistinctBy(look => (look.File, look.WeatherId)).ToDictionary(look => (look.File, look.WeatherId));
        effectChoices =
        [
            .. read.Looks.SelectMany(look => look.Effects)
                .Where(path => path.StartsWith(WeatherEffectSlot.Folder, StringComparison.OrdinalIgnoreCase))
                .Select(WeatherEffects.FileNameOf)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(name => new WeatherEffectSlot(name))
                .OrderBy(LookLayers.EffectNameOf)
                .ThenBy(slot => slot.Name),
        ];
        suggestions.Clear();
        hereReadAt = long.MinValue;
    }

    // Which zone the player is in decides which weathers are the game's own and which version is suggested. It is
    // read every few seconds rather than every frame: finding the zone's environment file reads a file.
    private void ReadWhereWeAre()
    {
        var now = System.Environment.TickCount64;
        if (now - hereReadAt < HereReadEveryMs)
        {
            return;
        }

        hereReadAt = now;
        hereWeathers = weathers.InThisZone();
        var file = borrowed.Here().File;
        if (file != hereFile || hereRegion is null)
        {
            (hereFile, hereRegion) = (file, catalogue is null ? null : WeatherTypes.RegionOf(catalogue, file));
            suggestions.Clear();
        }
    }

    private Pick CurrentPick()
    {
        var look = Desk.Composed();
        if (look.Source is { } source && VersionOf(source) is { } version)
        {
            var at = source.Hour is { } hour ? $", as it is at {Clock(hour)}" : string.Empty;
            return new Pick(version.Weather, $"Borrowed from {version.Zone}{at}.", version.WeatherId, TypeNamed(version.Weather), version, Native: false, Nothing: false);
        }

        if (Desk.IsOn(LookGroup.Weather) && Desk.WeatherId is { } id)
        {
            var name = NameOfWeather(id);
            return new Pick(name, "The game's own, effects and all.", id, TypeNamed(name), null, Native: true, Nothing: false);
        }

        if (EnvironmentDesk.LookGroups.All(group => !Desk.IsOn(group)) && !Desk.IsOn(LookGroup.Effects))
        {
            return InAZone
                ? new Pick("No change", "The scene's environment shows here.", null, null, null, Native: false, Nothing: true)
                : new Pick("The game's own weather", $"Showing {NameOfWeather(timeAndWeather.RealWeather)}{(Desk.IsOn(LookGroup.Time) ? ", hour held" : string.Empty)}.", timeAndWeather.RealWeather, null, null, Native: false, Nothing: true);
        }

        return new Pick(WornName() ?? "Your own look", "Set in the layers below.", null, null, null, Native: false, Nothing: false);
    }

    private string? WornName()
    {
        if (EnvironmentDesk.LookGroups.All(Desk.IsOn) && looks.Library.Looks.FirstOrDefault(look => look.Look == Desk.Draft) is { } saved)
        {
            return saved.Name;
        }

        var channels = Desk.Composed() with { DayTimeSeconds = null, WeatherId = null, Source = null };
        return StarterLooks.All.FirstOrDefault(starter => starter.Channels == channels)?.Name;
    }

    private void DrawWeather(string? whyNoLooks, string? whyNoTime)
    {
        var pick = CurrentPick();
        if (pick.WeatherId is { } id)
        {
            icons.Draw(id, ImGui.GetTextLineHeightWithSpacing() + ImGui.GetTextLineHeight());
        }
        else
        {
            Kit.Icon(pick.Nothing ? FontAwesomeIcon.CloudSun : FontAwesomeIcon.Palette, Palette.Accent);
        }

        ImGui.SameLine();
        using (ImRaii.Group())
        {
            ImGui.TextUnformatted(pick.Title);
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(Palette.Muted, pick.InForce);
            ImGui.PopTextWrapPos();
        }

        DrawChooser(pick, whyNoLooks, whyNoTime);
        DrawVersions(pick, whyNoLooks, whyNoTime);
    }

    private void DrawChooser(Pick pick, string? whyNoLooks, string? whyNoTime)
    {
        var whyNot = whyNoLooks is not null && whyNoTime is not null ? whyNoLooks : null;
        ImGui.SetNextItemWidth(-float.Epsilon);
        ImGui.SetNextWindowSizeConstraints(Vector2.Zero, new Vector2(float.MaxValue, ListHeight()));
        using (ImRaii.Disabled(whyNot is not null))
        using (var combo = ImRaii.Combo("##weather", "Choose a weather or look…"))
        {
            if (combo)
            {
                DrawChoices(pick, whyNoLooks, whyNoTime);
            }
        }

        Kit.Tip(whyNot ?? "Every weather in the game, and your looks.");
    }

    // The long list opens on whichever side of the box has more room, and never runs past the screen's edge.
    private static float ListHeight()
    {
        var screen = ImGui.GetMainViewport();
        var top = ImGui.GetCursorScreenPos().Y;
        var above = top - screen.WorkPos.Y;
        var below = screen.WorkPos.Y + screen.WorkSize.Y - top - ImGui.GetFrameHeight();
        var margin = Kit.Scaled(12f);
        return Math.Clamp(Math.Max(above, below) - margin, Kit.Scaled(160f), Kit.Scaled(560f));
    }

    private void DrawChoices(Pick pick, string? whyNoLooks, string? whyNoTime)
    {
        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        Kit.Search("##weather-search", "Weather, zone or region, e.g. snow, Il Mheg", ref search, ImGui.GetContentRegionAvail().X);
        using (ImRaii.Disabled(whyNoLooks is not null || pick.Nothing))
        {
            if (ImGui.Selectable(InAZone ? "No change: the scene's own environment" : "No change: the game's own weather", pick.Nothing))
            {
                ChooseNothing();
            }
        }

        Kit.Tip(pick.Nothing ? null : whyNoLooks ?? "Switches everything off. Your values are kept.");
        DrawLookChoices(whyNoLooks);
        if (catalogue is null)
        {
            Kit.MutedWrapped("Reading the zones' weathers…");
            return;
        }

        var found = WeatherTypes.Search(types, search);
        if (found.Count == 0)
        {
            Kit.Muted("No weather matches.");
        }

        WeatherKind? kind = null;
        foreach (var type in found)
        {
            if (type.Kind != kind)
            {
                kind = type.Kind;
                ImGui.Spacing();
                Kit.Heading(WeatherTypes.NameOf(type.Kind));
            }

            DrawTypeChoice(type, pick, whyNoLooks, whyNoTime);
        }
    }

    private void DrawLookChoices(string? whyNot)
    {
        var saved = looks.Library.Looks.Where(look => Mentions(look.Name)).ToList();
        if (saved.Count > 0)
        {
            ImGui.Spacing();
            Kit.Heading("Your looks");
        }

        using var unusable = ImRaii.Disabled(whyNot is not null);
        foreach (var look in saved)
        {
            SwatchStrip(LookSwatches.Of(ChannelsOf(look.Look)));
            ImGui.SameLine();
            if (ImGui.Selectable($"{look.Name}##saved"))
            {
                Desk.Wear(look.Look);
                sources.ForgetAll();
                bench.Say($"Using your look {look.Name}.");
            }

            Kit.Tip(whyNot ?? "Sets every layer. Weather and hour stay.");
        }

        var starters = StarterLooks.All.Where(starter => Mentions(starter.Name)).ToList();
        if (starters.Count > 0)
        {
            ImGui.Spacing();
            Kit.Heading("Starters");
        }

        foreach (var starter in starters)
        {
            SwatchStrip(LookSwatches.Of(starter.Channels));
            ImGui.SameLine();
            if (ImGui.Selectable($"{starter.Name}##starter"))
            {
                Desk.Wear(starter.Channels);
                sources.ForgetAll();
                bench.Say($"Using the starter {starter.Name}.");
            }

            Kit.Tip(whyNot ?? "Changes only the layers it sets.");
        }
    }

    private void DrawTypeChoice(WeatherType type, Pick pick, string? whyNoLooks, string? whyNoTime)
    {
        using var scope = ImRaii.PushId(type.Name);
        var native = NativeIdOf(type);
        var whyNot = native is not null && whyNoTime is null ? null : whyNoLooks;
        var suggested = Suggest(type);
        icons.Draw(type.Id, ImGui.GetTextLineHeight());
        ImGui.SameLine();
        SwatchStrip(suggested is null ? [] : SwatchesOf(suggested.Look));
        ImGui.SameLine();
        var where = native is not null ? "here" : type.Versions.Count == 1 ? type.Versions[0].Zone : $"{type.Versions.Count} places";
        using (ImRaii.Disabled(whyNot is not null))
        {
            if (ImGui.Selectable(type.Name, pick.Type == type))
            {
                Choose(type, whyNoLooks, whyNoTime);
            }
        }

        Kit.Tip(whyNot ?? (native is not null
            ? "The game draws it here, effects and all."
            : $"Borrowed. {suggested?.Why}"));
        var tagWidth = ImGui.CalcTextSize(where).X;
        ImGui.SameLine(ImGui.GetWindowContentRegionMax().X - tagWidth);
        ImGui.TextColored(native is not null ? Palette.Good : Palette.Muted, where);
    }

    // Under the weather: whether it is the game's own or another zone's, and which zone's.
    private void DrawVersions(Pick pick, string? whyNoLooks, string? whyNoTime)
    {
        if (pick.Type is not { } type)
        {
            return;
        }

        var suggested = Suggest(type);
        if (NativeIdOf(type) is { } id)
        {
            using (ImRaii.Disabled(whyNoTime is not null))
            {
                if (ImGui.RadioButton($"The game's own {type.Name}", pick.Native) && !pick.Native)
                {
                    UseTheGames(id, type.Name);
                }
            }

            Kit.Tip(whyNoTime ?? "The game draws it, effects and all, and it follows the hours.");
            ImGui.SameLine();
            using (ImRaii.Disabled(whyNoLooks is not null || suggested is null))
            {
                if (ImGui.RadioButton("Another zone's version", !pick.Native) && pick.Native && suggested is not null)
                {
                    Borrow(suggested.Look, whyNoTime);
                }
            }

            Kit.Tip(whyNoLooks ?? "Copies another zone's version into the layers, to change one by one.");
        }

        if (pick.Native || pick.Version is not { } version)
        {
            return;
        }

        ImGui.AlignTextToFramePadding();
        Kit.Muted("From");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(-float.Epsilon);
        using (ImRaii.Disabled(whyNoLooks is not null))
        using (var combo = ImRaii.Combo("##version", version.Zone, ImGuiComboFlags.HeightLarge))
        {
            if (combo)
            {
                foreach (var each in WeatherTypes.VersionsOf(type, suggested))
                {
                    DrawVersionChoice(each, each == version, each == suggested?.Look ? suggested : null, whyNoTime);
                }
            }
        }

        Kit.Tip(whyNoLooks ?? "Versions differ in light, colour and effects.");

        if (version.LeftBehind is { } leftBehind)
        {
            Kit.Notice(FontAwesomeIcon.Magic, leftBehind, Palette.Caution);
        }
    }

    private void DrawVersionChoice(BorrowableLook version, bool chosen, SuggestedVersion? suggested, string? whyNoTime)
    {
        using var scope = ImRaii.PushId($"{version.File}/{version.WeatherId}");
        SwatchStrip(SwatchesOf(version));
        ImGui.SameLine();
        if (version.LeftBehind is not null)
        {
            Kit.Icon(FontAwesomeIcon.Magic, Palette.Caution);
            ImGui.SameLine();
        }

        var also = version.AlsoIn.Count == 0 ? string.Empty : $" · {string.Join(" · ", version.AlsoIn.Take(3))}{(version.AlsoIn.Count > 3 ? " · …" : string.Empty)}";
        if (ImGui.Selectable($"{version.Zone}{(suggested is null ? string.Empty : " (suggested)")}{also}", chosen) && !chosen)
        {
            Borrow(version, whyNoTime);
        }

        var tip = version.AlsoIn.Count == 0 ? version.Region : $"{version.Region}. Also: {string.Join(", ", version.AlsoIn)}";
        tip = suggested is null ? tip : $"{tip}\n\n{suggested.Why}";
        Kit.Tip(version.LeftBehind is { } left ? $"{tip}\n\n{left}" : tip);
    }

    private void DrawTime(string? whyNot)
    {
        var held = Desk.IsOn(LookGroup.Time);
        var seconds = held ? Desk.DayTimeSeconds : board.RealDayTimeSeconds;
        ImGui.AlignTextToFramePadding();
        Kit.Icon(FontAwesomeIcon.Clock, Palette.Accent);
        ImGui.SameLine();
        ImGui.TextUnformatted("Time of day");
        ImGui.SameLine();
        using (ImRaii.Disabled(whyNot is not null))
        {
            if (ImGui.Checkbox("Hold the hour", ref held))
            {
                Desk.Switch(LookGroup.Time, held);
            }
        }

        Kit.Tip(whyNot ?? (held
            ? "The hour stays put for everyone here."
            : $"Off: {(InAZone ? "the scene's" : "the game's own")} clock runs. Moving the hour holds it."));

        using var unusable = ImRaii.Disabled(whyNot is not null);
        var hour = seconds / TimeOfDay.SecondsPerHour;
        ImGui.SetNextItemWidth(-float.Epsilon);
        using (ImRaii.PushColor(ImGuiCol.Text, held ? Palette.Text : Palette.Muted))
        {
            if (ImGui.SliderFloat("##hour", ref hour, 0f, 24f, $"{Clock(hour)} · {TimeOfDay.PartOf(seconds)}"))
            {
                SetHour(hour);
            }
        }

        DrawDayStrip(ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        Kit.Tip(whyNot ?? $"Game time here: {StageTitle.ClockOf(board.RealDayTimeSeconds)}. Borrowed weather is taken at this hour.");
        var first = true;
        foreach (var (name, moment) in TimeOfDay.Moments)
        {
            if (!first)
            {
                Kit.NextInRow(Kit.ButtonWidth(name));
            }

            first = false;
            if (Kit.Button(name, $"Hold the hour at {Clock(moment)}.", whyNot))
            {
                SetHour(moment);
            }
        }
    }

    // The day as a strip of colour along the foot of the hour, from night through sunrise and noon to sunset and night.
    private static void DrawDayStrip(Vector2 corner, Vector2 far)
    {
        var width = far.X - corner.X;
        var bottom = far.Y;
        var top = bottom - Kit.Scaled(3f);
        var list = ImGui.GetWindowDrawList();
        for (var index = 1; index < DayColours.Length; index++)
        {
            var (fromHour, fromColour) = DayColours[index - 1];
            var (toHour, toColour) = DayColours[index];
            var left = Palette.Packed(fromColour);
            var right = Palette.Packed(toColour);
            list.AddRectFilledMultiColor(
                new Vector2(corner.X + width * fromHour / 24f, top),
                new Vector2(corner.X + width * toHour / 24f, bottom),
                left,
                right,
                right,
                left);
        }
    }

    // A new hour holds the time, and every layer still as it was borrowed is taken again as it is at that hour.
    private void SetHour(float hour)
    {
        hour = TimeOfDay.Wrap(hour * TimeOfDay.SecondsPerHour) / TimeOfDay.SecondsPerHour;
        var look = Desk.Composed();
        var retimed = sources.AtHour(look, hour, Sample);
        foreach (var layer in LookLayers.Differing(look, retimed))
        {
            Desk.Take(layer, retimed);
        }

        Desk.Source = retimed.Source ?? Desk.Source;
        Desk.DayTimeSeconds = hour * TimeOfDay.SecondsPerHour;
        Desk.Switch(LookGroup.Time, true);
    }

    private void DrawLayers(string? whyNoLooks, string? whyNoGrade)
    {
        Kit.Heading("Layers");
        ImGui.SameLine();
        Kit.Muted("what the weather is made of");
        var look = Desk.Composed();
        var gameWeather = Desk.IsOn(LookGroup.Weather) && Desk.WeatherId is { } id ? NameOfWeather(id) : null;
        foreach (var layer in LookLayers.All)
        {
            DrawLayer(layer, look, gameWeather, layer == LookLayer.Grade ? whyNoGrade : whyNoLooks);
        }
    }

    private void DrawLayer(LookLayer layer, EnvironmentOverride look, string? gameWeather, string? whyNot)
    {
        using var scope = ImRaii.PushId((int)layer);
        var name = LookLayers.NameOf(layer);
        var from = sources.From(look, layer, Sample);
        var open = unfolded.Contains(layer);
        var rowStart = ImGui.GetCursorPosX();
        if (Kit.IconButton(open ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronRight, open ? "Hide values" : "Show values", bare: true))
        {
            if (!unfolded.Remove(layer))
            {
                unfolded.Add(layer);
            }
        }

        ImGui.SameLine();
        var on = Desk.IsOn(layer);
        using (ImRaii.Disabled(whyNot is not null))
        {
            if (ImGui.Checkbox("##on", ref on))
            {
                Desk.Switch(layer, on);
                sources.Forget(layer);
            }
        }

        Kit.Tip(whyNot ?? (on ? "On for everyone here." : $"Off: {(InAZone ? "the scene's" : "the game's")} own shows. Values kept."));
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(on ? Palette.Text : Palette.Muted, name);

        var (badge, ink, badgeTip) = BadgeOf(from, gameWeather);
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var badgeText = Kit.Fitted(badge, Kit.Scaled(WidestBadge) - ImGui.GetFrameHeight());
        var rightWidth = Kit.PillWidth(badgeText) + spacing + (Kit.IconButtonWidth + spacing) * 2f;
        var right = ImGui.GetWindowContentRegionMax().X - rightWidth;
        var summaryAt = MathF.Max(rowStart + Kit.Scaled(NameColumn), AfterLastItem());
        var summary = on ? LookLayers.Summary(look, layer) : InAZone ? "As the scene has it" : gameWeather is null ? "As the game has it" : $"As the game's {gameWeather} has it";
        var fitted = Kit.Fitted(summary, right - summaryAt - spacing);
        if (fitted.Length > 0)
        {
            ImGui.SameLine(summaryAt);
            ImGui.TextColored(Palette.Muted, fitted);
            Kit.Tip(fitted == summary ? null : summary);
        }

        // Where the name leaves no room, the badge and its buttons stand on the line below, at the right.
        if (right >= AfterLastItem())
        {
            ImGui.SameLine(right);
        }
        else
        {
            ImGui.SetCursorPosX(MathF.Max(rowStart, right));
        }

        Kit.Pill(badgeText, ink, Palette.Faded(ink, 0.15f), badgeTip);
        ImGui.SameLine();
        DrawTakeButton(layer, name, whyNot);
        ImGui.SameLine();
        DrawRevertButton(layer, from, whyNot);

        if (open)
        {
            DrawLayerValues(layer, whyNot);
        }
    }

    private (string Text, Vector4 Ink, string Tip) BadgeOf(LayerFrom from, string? gameWeather)
    {
        if (from.Origin == LayerOrigin.Game)
        {
            return InAZone
                ? ("The scene", Palette.Muted, "Unchanged: the scene's own shows.")
                : ("The game", Palette.Muted, gameWeather is null ? "Unchanged: the game's own shows." : $"Unchanged: the game's own {gameWeather} shows.");
        }

        if (from is { Origin: LayerOrigin.Borrowed, Source: { } source } && VersionOf(source) is { } version)
        {
            var at = source.Hour is { } hour ? $" as it is at {Clock(hour)}" : string.Empty;
            return (version.Zone, Palette.Cool, $"Borrowed: {version.Label}{at}.");
        }

        return ("Your own", Palette.Accent, "Your own values.");
    }

    private void DrawTakeButton(LookLayer layer, string name, string? whyNot)
    {
        if (Kit.IconButton(FontAwesomeIcon.ExchangeAlt, $"Take the {name.ToLowerInvariant()} from another weather", whyNot ?? (catalogue is null ? "Reading the zones' weathers…" : null)))
        {
            ImGui.OpenPopup(TakePopup);
        }

        using var popup = ImRaii.Popup(TakePopup);
        if (!popup)
        {
            return;
        }

        Kit.Muted($"Take the {name.ToLowerInvariant()} from…");
        foreach (var kind in types.GroupBy(type => type.Kind))
        {
            using var menu = ImRaii.Menu(WeatherTypes.NameOf(kind.Key));
            if (!menu)
            {
                continue;
            }

            foreach (var type in kind)
            {
                using var weather = ImRaii.Menu(type.Name);
                if (!weather)
                {
                    continue;
                }

                var suggested = Suggest(type);
                foreach (var version in WeatherTypes.VersionsOf(type, suggested))
                {
                    if (ImGui.MenuItem($"{version.Zone}##{version.File}", version == suggested?.Look ? "suggested" : string.Empty))
                    {
                        TakeLayer(layer, version);
                    }

                    Kit.Tip(version == suggested?.Look ? $"{version.Region}\n\n{suggested.Why}" : version.Region);
                }
            }
        }
    }

    private void TakeLayer(LookLayer layer, BorrowableLook version)
    {
        var source = new LookSource(version.File, version.WeatherId, HourNow);
        if (Sample(source) is not { } sampled)
        {
            bench.Say("Couldn't read that weather from the game's data.", isBad: true);
            return;
        }

        Desk.Take(layer, sampled);
        if (Desk.Source is { } whole && whole.File == source.File && whole.WeatherId == source.WeatherId)
        {
            sources.Forget(layer);
        }
        else
        {
            sources.MixIn(layer, source);
        }

        bench.Say($"The {LookLayers.NameOf(layer).ToLowerInvariant()} now comes from {version.Label}.");
    }

    // Back to the weather the look was taken from when the layer has been changed since. Otherwise back to the game's.
    private void DrawRevertButton(LookLayer layer, LayerFrom from, string? whyNot)
    {
        (BorrowableLook Version, EnvironmentOverride Look)? toWhole = from.Origin != LayerOrigin.Game
            && Desk.Source is { } whole
            && from.Source != whole
            && VersionOf(whole) is { } version
            && Sample(whole) is { } wholeLook
            && LookLayers.Has(wholeLook, layer)
                ? (version, wholeLook)
                : null;
        var tip = toWhole is { } back ? $"Back to {back.Version.Label}" : $"Back to {(InAZone ? "the scene's" : "the game's")} own";
        if (!Kit.IconButton(FontAwesomeIcon.Undo, tip, whyNot ?? (from.Origin == LayerOrigin.Game ? "Not changed." : null)))
        {
            return;
        }

        sources.Forget(layer);
        if (toWhole is { } restore)
        {
            Desk.Take(layer, restore.Look);
        }
        else
        {
            Desk.Switch(layer, false);
        }
    }

    // Changing a value switches its layer on, so a host sees at once what the change does.
    private void DrawLayerValues(LookLayer layer, string? whyNot)
    {
        using var indent = ImRaii.PushIndent(Kit.IconButtonWidth);
        using var unusable = ImRaii.Disabled(whyNot is not null);
        var (draft, effects) = (Desk.Draft, Desk.Effects);
        controls.Draw(layer, Desk, effectChoices);
        var quietlyHeld = draft with { Grade = GradeLimits.Enforce(draft.Grade) };
        if ((Desk.Draft != draft && Desk.Draft != quietlyHeld || Desk.Effects != effects) && !Desk.IsOn(layer))
        {
            Desk.Switch(layer, true);
        }

        if (layer == LookLayer.Effects && catalogue is not null && effectChoices.Count == 0)
        {
            Kit.MutedWrapped("No weather effects to offer.");
        }

        ImGui.Spacing();
    }

    private void DrawShortcuts(string? whyNot)
    {
        if (Kit.Button("Copy from the game", "Fills the layers with what the game shows now, all left off.", whyNot))
        {
            board.CopyTheRealWorld();
            sources.ForgetAll();
        }

        Kit.NextInRow(Kit.ButtonWidth("All on"));
        if (Kit.Button("All on", null, whyNot))
        {
            Desk.SwitchEveryLook(true);
        }

        Kit.NextInRow(Kit.ButtonWidth("All off"));
        if (Kit.Button("All off", "Includes the hour and weather.", Desk.SwitchedOnCount == 0 ? "Nothing is on." : null))
        {
            Desk.SwitchEverythingOff();
            sources.ForgetAll();
        }

        Kit.NextInRow(Kit.ButtonWidth("Save as a look"));
        if (Kit.Button("Save as a look", "Name these values to pick again from the weather list.", whyNot))
        {
            ImGui.OpenPopup(SavePopup);
        }

        DrawSaving();
    }

    private void DrawSaving()
    {
        using var popup = ImRaii.Popup(SavePopup);
        if (!popup)
        {
            return;
        }

        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(Kit.Room(Kit.Scaled(200f)));
        var entered = ImGui.InputTextWithHint("##look-name", "e.g. Blizzard", ref lookName, LookNameLength, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        var name = lookName.Trim();
        var replaces = looks.Library.Looks.Any(look => string.Equals(look.Name, name, StringComparison.OrdinalIgnoreCase));
        if ((Kit.Button(replaces ? "Replace" : "Save", replaces ? $"Replaces your look {name}." : "Weather effects, hour and weather aren't saved.", name.Length == 0 ? "Name it first." : null) || entered && name.Length > 0))
        {
            looks.Library.Save(name, Desk.Draft);
            looks.Persist();
            bench.Say($"Saved your look {name}.");
            ImGui.CloseCurrentPopup();
        }
    }

    private void Choose(WeatherType type, string? whyNoLooks, string? whyNoTime)
    {
        if (NativeIdOf(type) is { } id && whyNoTime is null)
        {
            UseTheGames(id, type.Name);
        }
        else if (whyNoLooks is not null)
        {
            bench.Say(whyNoLooks, isBad: true);
        }
        else if (Suggest(type) is { } suggested)
        {
            Borrow(suggested.Look, whyNoTime);
        }
        else
        {
            bench.Say($"No zone to borrow {type.Name} from.", isBad: true);
        }
    }

    // Every layer goes back to the game's, so the game draws its own weather, except a colour grade of the host's own:
    // a grade is a choice of style that sits over any weather.
    private void UseTheGames(byte id, string name)
    {
        var ownGrade = sources.From(Desk.Composed(), LookLayer.Grade, Sample).Origin == LayerOrigin.Own;
        foreach (var layer in LookLayers.All.Where(layer => layer != LookLayer.Grade || !ownGrade))
        {
            Desk.Switch(layer, false);
        }

        Desk.Source = null;
        sources.ForgetAll();
        Desk.WeatherId = id;
        Desk.Switch(LookGroup.Weather, true);
        bench.Say(ownGrade ? $"The game's own {name} is in force, under your colour grade." : $"The game's own {name} is in force.");
    }

    // A borrowed weather is frozen at the hour it is taken, so an hour that is not held yet is held there, or the sun
    // and moon would move on under borrowed light.
    private void Borrow(BorrowableLook version, string? whyNoTime)
    {
        var hour = HourNow;
        var source = new LookSource(version.File, version.WeatherId, hour);
        if (Sample(source) is not { } sampled)
        {
            bench.Say("Couldn't read that weather from the game's data.", isBad: true);
            return;
        }

        var ownGrade = sources.From(Desk.Composed(), LookLayer.Grade, Sample).Origin == LayerOrigin.Own ? Desk.Draft.Grade : (GradeLook?)null;
        Desk.Wear(sampled with { Source = source });
        if (ownGrade is { } grade)
        {
            Desk.Draft = Desk.Draft with { Grade = grade };
            Desk.Switch(LookGroup.Grade, true);
        }

        Desk.Switch(LookGroup.Weather, false);
        sources.ForgetAll();
        var holds = !Desk.IsOn(LookGroup.Time) && whyNoTime is null;
        if (holds)
        {
            Desk.DayTimeSeconds = hour * TimeOfDay.SecondsPerHour;
            Desk.Switch(LookGroup.Time, true);
        }

        bench.Say($"Borrowed {version.Label} as at {Clock(hour)}.{(holds ? " Hour held to match." : string.Empty)}");
    }

    private void ChooseNothing()
    {
        Desk.SwitchEverythingOff();
        sources.ForgetAll();
    }

    private EnvironmentOverride? Sample(LookSource source)
    {
        var hour = source.Hour ?? SwatchHour;
        var key = (source.File, source.WeatherId, hour);
        if (!samples.TryGetValue(key, out var known))
        {
            if (samples.Count >= MostKept)
            {
                samples.Clear();
            }

            known = VersionOf(source) is { } version ? borrowed.Look(version, hour * TimeOfDay.SecondsPerHour, withTheHour: false) : null;
            samples[key] = known;
        }

        return known;
    }

    // Reading a weather reads its zone's file, so a long list fills in a few rows a frame rather than all at once.
    private IReadOnlyList<Swatch> SwatchesOf(BorrowableLook look)
    {
        var key = (look, SwatchHour);
        if (swatches.TryGetValue(key, out var known))
        {
            return known;
        }

        if (swatchBudget-- <= 0)
        {
            return [];
        }

        if (swatches.Count >= MostKept)
        {
            swatches.Clear();
        }

        known = Sample(new LookSource(look.File, look.WeatherId, SwatchHour)) is { } sampled ? LookSwatches.Of(sampled) : [];
        swatches[key] = known;
        return known;
    }

    private static void SwatchStrip(IReadOnlyList<Swatch> shown)
    {
        var side = ImGui.GetTextLineHeight();
        var gap = Kit.Scaled(2f);
        var corner = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        for (var index = 0; index < Math.Min(shown.Count, SwatchesInARow); index++)
        {
            var at = corner + new Vector2(index * (side + gap), 0f);
            list.AddRectFilled(at, at + new Vector2(side, side), Palette.Packed(new Vector4(shown[index].Colour, 1f)), Kit.Scaled(2f));
        }

        ImGui.Dummy(new Vector2(SwatchesInARow * (side + gap) - gap, side));
    }

    private SuggestedVersion? Suggest(WeatherType type)
    {
        if (!suggestions.TryGetValue(type, out var suggested))
        {
            suggested = WeatherTypes.Suggest(type, hereFile, hereRegion);
            suggestions[type] = suggested;
        }

        return suggested;
    }

    private byte? NativeIdOf(WeatherType type) =>
        hereWeathers.FirstOrDefault(weather => string.Equals(weather.Name, type.Name, StringComparison.OrdinalIgnoreCase))?.Id;

    private BorrowableLook? VersionOf(LookSource source) => versions.GetValueOrDefault((source.File, source.WeatherId));

    private WeatherType? TypeNamed(string name) => types.FirstOrDefault(type => string.Equals(type.Name, name, StringComparison.OrdinalIgnoreCase));

    private string NameOfWeather(byte id) => weathers.Everywhere.FirstOrDefault(entry => entry.Id == id)?.Name ?? $"weather {id}";

    private bool Mentions(string name) => search.Trim().Length == 0 || name.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase);

    private static EnvironmentOverride ChannelsOf(EnvironmentSample look) => new(Fog: look.Fog, Sun: look.Sun, Clouds: look.Clouds, Grade: look.Grade);

    // Where the next item on the line may start, in the window's own terms as SameLine takes them.
    private static float AfterLastItem() =>
        ImGui.GetItemRectMax().X - ImGui.GetWindowPos().X + ImGui.GetScrollX() + ImGui.GetStyle().ItemSpacing.X;

    private static string Clock(float hour) => StageTitle.ClockOf(hour * TimeOfDay.SecondsPerHour);
}
