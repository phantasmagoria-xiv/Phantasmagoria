using System.Collections.Concurrent;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;

namespace Phantasmagoria.Ui.Widgets;

// Sends a picture or model from this computer to the group's library, and takes one out of it. The file is read and sent
// away from the frame. What Lantern answers comes back to the frame, where the panel picks it up.
internal sealed class AssetUploader(LanternLink lantern, UploadKind kind)
{
    private readonly FileDialogManager dialogs = new();
    private readonly ConcurrentQueue<Action> answered = new();
    private string? path;
    private string? folder;
    private string? whyNotTheFile;
    private string name = string.Empty;
    private string suggested = string.Empty;
    private bool rights;
    private volatile bool sending;
    private volatile bool removing;
    private string? outcome;
    private bool outcomeIsBad;
    private (string Digest, string Why)? removal;

    private string Noun => kind == UploadKind.Picture ? "picture" : "model";

    private string Filter => $"{(kind == UploadKind.Picture ? "Pictures" : "glTF models")}{{{string.Join(',', UploadCheck.Endings(kind))}}}";

    // Only the group's owner and its editors may change its library.
    public string? WhyNotAnEditor(Guid troupe) =>
        lantern.Me?.Troupes.FirstOrDefault(each => each.TroupeId == troupe) is { MayRegisterVenues: true } ? null : "Ask the group's owner to make you an editor.";

    // Drawn every frame the panel is, open or folded: the file window, and whatever Lantern has answered since.
    public void DrawEveryFrame()
    {
        while (answered.TryDequeue(out var answer))
        {
            answer();
        }

        dialogs.Draw();
    }

    public void Draw(Guid troupe, (int Held, int Most) count, Action<UploadedAsset> uploaded)
    {
        Kit.MutedWrapped(kind == UploadKind.Picture
            ? "PNG, JPEG, WebP or GIF, up to 8 MB. Shrunk to 1024 px. Up to 48 frames."
            : "Binary glTF (.glb), up to 16 MB and 20,000 triangles.");
        if (Kit.IconTextButton(FontAwesomeIcon.FolderOpen, "Choose a file…", null, sending ? "Sending…" : null))
        {
            dialogs.OpenFileDialog($"Choose a {Noun} to upload", Filter, (chosen, paths) => Take(chosen ? paths.FirstOrDefault() : null), 1, folder, false);
        }

        ImGui.SameLine();
        Kit.Muted(path is null ? "No file chosen" : Path.GetFileName(path));
        if (whyNotTheFile is not null)
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, whyNotTheFile, Palette.Caution);
        }

        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##upload-name", "a name", ref name, UploadCheck.LongestName * 4);
        ImGui.Checkbox("I made this or may use it", ref rights);
        Kit.Tip("It must also follow the game's terms and the website's rules.");

        var nobody = WhyNotAnEditor(troupe)
            ?? (count.Held >= count.Most ? $"{count.Held} of {count.Most} {Noun}s used. Remove one first." : null);
        var refusal = nobody
            ?? (sending ? "Sending…" : null)
            ?? (path is null ? $"Choose a {Noun} first." : null)
            ?? whyNotTheFile
            ?? UploadCheck.WhyNotNamed(name)
            ?? (!rights ? "Tick the rights box first." : null);
        if (Kit.IconTextButton(FontAwesomeIcon.Upload, "Upload", "Adds it to the group's library.", refusal) && path is not null)
        {
            Send(troupe, path, name.Trim(), uploaded);
        }

        if (nobody is not null)
        {
            Kit.MutedWrapped(nobody);
        }

        if (outcome is not null)
        {
            Kit.Notice(outcomeIsBad ? FontAwesomeIcon.ExclamationTriangle : FontAwesomeIcon.CheckCircle, outcome, outcomeIsBad ? Palette.Caution : Palette.Accent);
        }
    }

    // For the group's own pictures and models only: what the venue takes from the workshop is not the group's to remove.
    public void DrawRemove(Guid troupe, string digest, string itemName, Action removed)
    {
        var question = kind == UploadKind.Picture
            ? $"Remove {itemName} from the group? Nobody can download it after this."
            : $"Remove {itemName} from the group? Nobody can download it after this. Its picture stays.";
        if (Confirm.Button("Remove from the group", question, $"Remove {Noun}", whyNot: WhyNotAnEditor(troupe) ?? (removing ? "Removing…" : null)))
        {
            Remove(troupe, digest, removed);
        }

        if (removal is { } refused && refused.Digest == digest)
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, refused.Why, Palette.Caution);
        }
    }

    private void Take(string? chosen)
    {
        if (chosen is null)
        {
            return;
        }

        (path, folder, outcome) = (chosen, Path.GetDirectoryName(chosen), null);
        if (name.Trim().Length == 0 || name == suggested)
        {
            name = suggested = UploadCheck.NameFrom(chosen);
        }

        try
        {
            whyNotTheFile = UploadCheck.WhyNotBeforeReading(kind, chosen, new FileInfo(chosen).Length);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            whyNotTheFile = $"Couldn't read that file: {failure.Message}";
        }
    }

    private void Send(Guid troupe, string file, string chosenName, Action<UploadedAsset> uploaded)
    {
        (sending, outcome) = (true, null);
        lantern.DoQuietly(async (client, cancellation) =>
        {
            try
            {
                var bytes = await File.ReadAllBytesAsync(file, cancellation);
                if (UploadCheck.WhyNot(kind, bytes) is { } whyNot)
                {
                    Tell(whyNot);
                    return;
                }

                var kept = kind == UploadKind.Picture
                    ? await client.UploadPictureAsync(troupe, chosenName, bytes, cancellation)
                    : await client.UploadModelAsync(troupe, chosenName, bytes, cancellation);
                answered.Enqueue(() =>
                {
                    (path, whyNotTheFile, name, suggested, rights) = (null, null, string.Empty, string.Empty, false);
                    (outcome, outcomeIsBad) = (kept.Picture is null ? $"Uploaded {chosenName}." : $"Uploaded {chosenName}, and its picture.", false);
                    uploaded(kept);
                });
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                Tell($"Couldn't read that file: {failure.Message}");
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                Tell("Not uploaded: Lantern timed out. Try again or use a smaller file.");
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                Tell($"Not uploaded: {failure.Message}");
            }
            finally
            {
                sending = false;
            }
        });
    }

    private void Remove(Guid troupe, string digest, Action removed)
    {
        (removing, removal) = (true, null);
        lantern.DoQuietly(async (client, cancellation) =>
        {
            try
            {
                await (kind == UploadKind.Picture ? client.RemovePictureAsync(troupe, digest, cancellation) : client.RemoveModelAsync(troupe, digest, cancellation));
                answered.Enqueue(removed);
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                answered.Enqueue(() => removal = (digest, "Not removed: Lantern timed out. Try again."));
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                answered.Enqueue(() => removal = (digest, $"Not removed: {failure.Message}"));
            }
            finally
            {
                removing = false;
            }
        });
    }

    // Said on the frame, where the panel reads it.
    private void Tell(string whyNot) => answered.Enqueue(() => (outcome, outcomeIsBad) = (whyNot, true));
}
