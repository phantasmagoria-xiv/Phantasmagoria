using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Loading;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Net;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Settings;

// How scenes load and where downloads are kept.
internal sealed class StoragePage(CacheFolder cache, VenueCache venues, TableauSharing sharing, SceneRealiser realiser) : ISettingsPage
{
    private readonly CacheFolderPicker picker = new(cache);

    public string Title => "Storage";

    public void Draw()
    {
        Kit.Heading("Loading");
        var choices = cache.Choices;
        var preload = choices.PreloadTheWard;
        if (ImGui.Checkbox("Preload ward venues", ref preload))
        {
            cache.Change(choices with { PreloadTheWard = preload });
        }

        Kit.Tip("Standing in a ward, the service reads the scenes you've kept of every venue there, so walking into one doesn't wait on it.");
        var perFrame = choices.ObjectsPerFrame;
        ImGui.SetNextItemWidth(Kit.Scaled(220f));
        if (ImGui.SliderInt("Objects placed per frame", ref perFrame, LoadingChoices.FewestObjectsPerFrame, LoadingChoices.MostObjectsPerFrame))
        {
            cache.Change(choices with { ObjectsPerFrame = perFrame });
        }

        Kit.Tip($"Arriving somewhere, a scene goes into the world this many objects a frame. Fewer is smoother, more fills in faster. Usually {LoadingChoices.DefaultObjectsPerFrame}.");
        var megabytes = choices.MostMegabytes;
        ImGui.SetNextItemWidth(Kit.Scaled(220f));
        if (ImGui.SliderInt("Cache limit (MB)", ref megabytes, LoadingChoices.FewestMegabytes, LoadingChoices.MostAllowedMegabytes, "%d MB", ImGuiSliderFlags.Logarithmic))
        {
            cache.Change(choices with { MostMegabytes = megabytes });
        }

        Kit.Tip("When the plugin loads, the downloads used longest ago are removed until the cache fits. Venue scenes are small and always kept.");
        DrawUse();

        ImGui.Spacing();
        Kit.Heading("Cache folder");
        picker.Draw();

        ImGui.Spacing();
        Kit.Heading("Here");
        Kit.MutedWrapped($"Last venue scene: {sharing.LastArrival}.");
        Kit.MutedWrapped($"Venue scenes in memory: {venues.Held} ({venues.Preloaded} read ahead). {(realiser.IsArriving ? "Still placing." : "All placed.")}");

    }

    private void DrawUse()
    {
        var use = cache.IsMeasuring ? "Measuring…" : $"{cache.Bytes / (1024d * 1024d):N0} MB in {cache.Files:N0} files";
        Kit.Muted(use);
        ImGui.SameLine();
        if (Kit.Button("Measure again", whyNot: cache.IsMeasuring ? "Measuring now." : null))
        {
            cache.Measure();
        }

        ImGui.SameLine();
        if (Confirm.Button("Empty the cache", "This removes every downloaded picture, model and kept venue scene. What a scene still needs is downloaded again, so venues load slower once.", "Empty it"))
        {
            venues.Clear();
            cache.Empty();
        }
    }
}
