using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Text;
using Dalamud.Plugin.Services;
using Google.Protobuf;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Scenes;
using Wire = Phantasmagoria.V1;

namespace Phantasmagoria.Net;

// The last snapshot of each venue stage this player joined, kept on disk under the digest Lantern gave it. Attending
// names that digest, and while the stage still matches Lantern sends no tableau at all. Files are read and decoded away
// from the frame: on arriving, and for every venue of the ward as soon as one stands in it.
internal sealed class VenueCache(string folder, IPluginLog log)
{
    private const string Ending = ".tab";
    private const int DigestLength = 64;

    private readonly ConcurrentDictionary<string, Kept> held = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> reading = new(StringComparer.Ordinal);
    private string? preloadedWard;
    private int preloaded;

    public sealed record Kept(string Digest, long Revision, Scene Scene);

    public Action<Scene> Warm { get; set; } = _ => { };

    public int Held => held.Count;

    public int Preloaded => preloaded;

    public Kept? Peek(SharedStage stage) => held.GetValueOrDefault(NameOf(stage.StageKey, stage.VenueId));

    // Read now, on the frame, only when Lantern has just said the kept copy is current and it hasn't been read yet.
    public Kept? Take(SharedStage stage) => Peek(stage) ?? Read(Path.Combine(folder, NameOf(stage.StageKey, stage.VenueId)));

    public void Begin(SharedStage stage)
    {
        var name = NameOf(stage.StageKey, stage.VenueId);
        if (!held.ContainsKey(name) && reading.TryAdd(name, 0))
        {
            _ = Task.Run(() => ReadInto(name));
        }
    }

    // Every kept stage of the ward, read once while standing in it, with what their scenes need warmed up.
    public void PreloadTheWard(string ward)
    {
        if (ward == preloadedWard)
        {
            return;
        }

        preloadedWard = ward;
        _ = Task.Run(() =>
        {
            if (!Directory.Exists(folder))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(folder, $"{ward}-*{Ending}"))
            {
                var name = Path.GetFileName(file);
                if (preloadedWard != ward)
                {
                    return;
                }

                if (!held.ContainsKey(name) && reading.TryAdd(name, 0))
                {
                    ReadInto(name);
                    Interlocked.Increment(ref preloaded);
                }
            }
        });
    }

    public void Keep(SharedStage stage, string digest, long revision, Wire.Tableau tableau, Scene scene)
    {
        if (digest.Length != DigestLength)
        {
            return;
        }

        var name = NameOf(stage.StageKey, stage.VenueId);
        held[name] = new Kept(digest, revision, scene);
        _ = Task.Run(() =>
        {
            try
            {
                Directory.CreateDirectory(folder);
                var body = tableau.ToByteArray();
                var bytes = new byte[DigestLength + sizeof(long) + body.Length];
                Encoding.ASCII.GetBytes(digest, bytes);
                BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(DigestLength), revision);
                body.CopyTo(bytes, DigestLength + sizeof(long));
                var path = Path.Combine(folder, name);
                File.WriteAllBytes(path + ".part", bytes);
                File.Move(path + ".part", path, overwrite: true);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                log.Warning(failure, "Could not keep the scene of {Stage}", stage.StageKey);
            }
        });
    }

    // Nothing of a venue the player stopped joining stays on this computer.
    public void Forget(Guid venueId)
    {
        var ending = $".{venueId:N}{Ending}";
        foreach (var name in held.Keys.Where(name => name.EndsWith(ending, StringComparison.Ordinal)))
        {
            held.TryRemove(name, out _);
        }

        _ = Task.Run(() =>
        {
            try
            {
                foreach (var file in Directory.Exists(folder) ? Directory.EnumerateFiles(folder, $"*{ending}") : [])
                {
                    File.Delete(file);
                }
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                log.Warning(failure, "Could not forget a venue's kept scenes");
            }
        });
    }

    public void Clear()
    {
        held.Clear();
        preloadedWard = null;
        preloaded = 0;
    }

    private static string NameOf(string stageKey, Guid venueId) => $"{stageKey}.{venueId:N}{Ending}";

    private void ReadInto(string name)
    {
        try
        {
            if (Read(Path.Combine(folder, name)) is { } kept)
            {
                held[name] = kept;
                Warm(kept.Scene);
            }
        }
        finally
        {
            reading.TryRemove(name, out _);
        }
    }

    private Kept? Read(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var bytes = File.ReadAllBytes(path);
            if (bytes.Length < DigestLength + sizeof(long))
            {
                return null;
            }

            var digest = Encoding.ASCII.GetString(bytes, 0, DigestLength);
            var revision = BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(DigestLength));
            var scene = TableauWire.FromWire(Wire.Tableau.Parser.ParseFrom(bytes, DigestLength + sizeof(long), bytes.Length - DigestLength - sizeof(long)));
            return SceneBudget.Admits(scene) ? new Kept(digest, revision, scene) : null;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidProtocolBufferException)
        {
            log.Warning(failure, "A kept venue scene could not be read and was skipped");
            return null;
        }
    }
}
