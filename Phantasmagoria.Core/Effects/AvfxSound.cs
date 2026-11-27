namespace Phantasmagoria.Core.Effects;

// An effect's sound is played by an emitter that names a sound file and a sound in it. A silenced copy names neither,
// and where such an emitter does nothing else, the timeline no longer starts it at all. Every block keeps its length,
// so the copy is otherwise the file that was read.
public static class AvfxSound
{
    private const int NoSound = -1;

    // The silenced copy, or nothing if the file is not an effect or plays no sound.
    public static byte[]? Silenced(ReadOnlySpan<byte> file)
    {
        if (AvfxChunk.Read(file, out var after) is not { Name: "AVFX" } root)
        {
            return null;
        }

        var changed = false;
        var onlySound = new HashSet<int>();
        var index = 0;
        foreach (var emitter in root.All("Emit"))
        {
            if (Hushed(emitter))
            {
                changed = true;
                if (!emitter.All("ItPr").Any() && !emitter.All("ItEm").Any())
                {
                    onlySound.Add(index);
                }
            }

            index++;
        }

        foreach (var item in root.All("TmLn").SelectMany(timeline => timeline.All("Item")))
        {
            changed |= Unstarted(item, onlySound);
        }

        return changed ? root.Write(after) : null;
    }

    public static bool PlaysSound(ReadOnlySpan<byte> file) =>
        AvfxChunk.Read(file) is { Name: "AVFX" } root && root.All("Emit").Any(emitter => Names(emitter) || emitter.Find("SdNo")?.Int is >= 0);

    private static bool Names(AvfxChunk emitter) => emitter.Find("SdNm") is { Text.Length: > 0 };

    private static bool Hushed(AvfxChunk emitter)
    {
        var hushed = false;
        if (Names(emitter))
        {
            var name = emitter.Find("SdNm")!;
            name.Payload = new byte[name.Payload!.Length];
            hushed = true;
        }

        if (emitter.Find("SdNo") is { Int: >= 0 } number)
        {
            number.Payload = AvfxChunk.Of("SdNo", NoSound).Payload!;
            hushed = true;
        }

        return hushed;
    }

    // A timeline item lists its entries one after another, each opening with whether it is on and naming its emitter
    // further along. An entry for an emitter that only played sound is turned off.
    private static bool Unstarted(AvfxChunk item, IReadOnlySet<int> onlySound)
    {
        var changed = false;
        AvfxChunk? enabled = null;
        foreach (var field in item.Children ?? [])
        {
            if (field.Name == "bEna")
            {
                enabled = field;
            }
            else if (field.Name == "EmNo" && field.Int is { } emitter && onlySound.Contains(emitter) && enabled is { Payload: { } on } && on.Any(part => part != 0))
            {
                enabled.Payload = new byte[on.Length];
                changed = true;
            }
        }

        return changed;
    }
}
