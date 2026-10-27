using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Graphics.Environment;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Interop.Atmosphere;

// Plays the directed weather effects through the game's own weather renderer (docs/18-weather-effects.md). After the
// game copies or blends its weather into the rendered environment state, the state's two effect slots are written
// with the look's files, tints, sizes and fade. The renderer then loads, cross-fades, tints and sizes them as it would
// its own, and keeps the near one on the camera. Writing nothing is stopping: the next copy puts the zone's own slots
// back and the renderer fades to them.
//
// The far effect is drawn about where its instance stands, and the game never moves it from the zone's origin, which
// is far from any yard. On a yard it is kept over the plot's middle, at the player's height, so distant lightning stands
// round the venue as it stands round the zone. Rooms are built about the origin and are left alone.
internal sealed unsafe class WeatherEffectsStage : IDisposable
{
    private const CapabilityId Capability = CapabilityId.WeatherEffects;
    private const int RenderedState = 0x58;

    // The rendered state's effect block, as the game fills it from the weather's effect timeline.
    private const int FlashColour = 0x290;
    private const int FlashRate = 0x29C;
    private const int FarTint = 0x2A0;
    private const int NearTint = 0x2AC;
    private const int FarSize = 0x2B8;
    private const int NearSize = 0x2BC;
    private const int FarPath = 0x2C0;
    private const int NearPath = 0x2C8;
    private const int FadeSeconds = 0x2D0;
    private const int RoofTest = 0x2D4;
    private const int BlockLength = RoofTest + 1 - FlashColour;

    // The renderer's two slots, far first, each with the file and instance playing and the file and instance fading out.
    private const int RendererSlots = 0x130;
    private const int RendererSlotSize = 0x48;
    private const int PlayingPath = 0x00;
    private const int PlayingInstance = 0x08;
    private const int FadingPath = 0x10;
    private const int FadingInstance = 0x18;
    private const int NextPath = 0x28;

    // An instance's unscaled placing. The renderer scales it into the effect every frame (ffxiv_dx11 0x140391290).
    private const int InstanceTranslation = 0x50;

    // The renderer keeps the last path pointer it was handed, to compare by, and reads the text when it loads. So a
    // path once handed over is never freed, not even when the plugin unloads. One string per name, for the game's life.
    private static readonly Dictionary<string, nint> Held = new(StringComparer.Ordinal);
    private static readonly HashSet<nint> HeldPointers = [];

    private readonly IFramework framework;
    private readonly IObjectTable objects;
    private readonly EnvironmentDirector director;
    private readonly CapabilityRegistry capabilities;
    private readonly IPluginLog log;
    private readonly byte* renderer;
    private readonly byte[] gameBlock = new byte[BlockLength];
    private Vector3? middle;
    private bool wrote;
    private bool faulted;
    private bool selfTestPassed;

    public WeatherEffectsStage(ISigScanner scanner, IFramework framework, IObjectTable objects, EnvironmentDirector director, CapabilityRegistry capabilities, IPluginLog log)
    {
        (this.framework, this.objects, this.director, this.capabilities, this.log) = (framework, objects, director, capabilities, log);
        if (!scanner.TryScanText(Signatures.WeatherRendererCall, out var call))
        {
            capabilities.Report(Capability, CapabilityState.SignatureMissing);
            return;
        }

        renderer = (byte*)(call + 7 + *(int*)(call + 3));
        capabilities.Report(Capability, CapabilityState.AwaitingSelfTest);
        framework.Update += FindTheMiddle;
    }

    public bool IsReady => renderer != null;

    public Func<bool> FlashingGranted { get; set; } = () => false;

    public Func<FlashLimit> FlashLimitChosen { get; set; } = () => default;

    // The yard being staged, whose middle the far effect stands over.
    public Func<PlotLand?> Land { get; set; } = () => null;

    public WeatherEffectsLook? Playing { get; private set; }

    public WeatherSlots? Written { get; private set; }

    public Vector3? Middle => middle;

    public void Dispose()
    {
        if (!IsReady)
        {
            return;
        }

        framework.Update -= FindTheMiddle;
        if (framework.IsInFrameworkUpdateThread)
        {
            GiveBackTheGamesOwn();
        }
    }

    // Called once the game has copied or blended its weather into the rendered state, before its renderer reads it.
    public void Play(EnvState* destination)
    {
        if (!IsReady || faulted)
        {
            return;
        }

        try
        {
            var look = director.DirectWeatherEffects();
            Playing = look;
            if (look is null)
            {
                (Written, wrote) = (null, false);
                return;
            }

            var slots = WeatherSlots.For(look, FlashingGranted(), FlashLimitChosen());
            Write((byte*)destination, slots);
            (Written, wrote) = (slots, true);
            PlaceTheFarEffect();
            ConfirmOnceTheRendererTakesIt();
        }
        catch (Exception failure)
        {
            (faulted, Playing, Written, wrote) = (true, null, null, false);
            capabilities.Report(Capability, CapabilityState.Faulted, failure.Message);
            log.Error(failure, "Weather effects stopped after a failure while handing them to the game");
        }
    }

    private void Write(byte* state, in WeatherSlots slots)
    {
        new ReadOnlySpan<byte>(state + FlashColour, BlockLength).CopyTo(gameBlock);
        *(Vector3*)(state + FlashColour) = slots.FlashColour;
        *(float*)(state + FlashRate) = slots.FlashRate;
        *(Vector3*)(state + FarTint) = slots.FarTint;
        *(Vector3*)(state + NearTint) = slots.NearTint;
        *(float*)(state + FarSize) = slots.FarSize;
        *(float*)(state + NearSize) = slots.NearSize;
        *(nint*)(state + FarPath) = Hold(slots.FarPath);
        *(nint*)(state + NearPath) = Hold(slots.NearPath);
        *(float*)(state + FadeSeconds) = slots.FadeSeconds;
        state[RoofTest] = slots.RoofTest;
    }

    // Only an instance playing one of the stage's own files is moved. The zone's own are never touched.
    private void PlaceTheFarEffect()
    {
        if (middle is not { } over)
        {
            return;
        }

        var far = renderer + RendererSlots;
        Place(far + PlayingPath, far + PlayingInstance, over);
        Place(far + FadingPath, far + FadingInstance, over);
    }

    private static void Place(byte* path, byte* instance, Vector3 over)
    {
        var effect = *(byte**)instance;
        if (effect != null && HeldPointers.Contains(*(nint*)path))
        {
            *(Vector3*)(effect + InstanceTranslation) = over;
        }
    }

    // The renderer has taken a file of the stage's once it is loading or playing one.
    private void ConfirmOnceTheRendererTakesIt()
    {
        if (selfTestPassed)
        {
            return;
        }

        for (var slot = renderer + RendererSlots; slot < renderer + RendererSlots + (2 * RendererSlotSize); slot += RendererSlotSize)
        {
            if (HeldPointers.Contains(*(nint*)(slot + PlayingPath)) || HeldPointers.Contains(*(nint*)(slot + NextPath)))
            {
                selfTestPassed = true;
                capabilities.ConfirmSelfTest(Capability);
                return;
            }
        }
    }

    // The next copy would do the same. This only spares the frame between unloading and that copy.
    private void GiveBackTheGamesOwn()
    {
        var manager = (byte*)EnvManager.Instance();
        if (wrote && manager != null)
        {
            gameBlock.CopyTo(new Span<byte>(manager + RenderedState + FlashColour, BlockLength));
        }

        wrote = false;
    }

    private void FindTheMiddle(IFramework _) =>
        middle = Land() is { } land && objects.LocalPlayer is { } player ? new Vector3(land.Middle.X, player.Position.Y, land.Middle.Y) : null;

    private static nint Hold(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return 0;
        }

        if (!Held.TryGetValue(path, out var held))
        {
            var bytes = Encoding.ASCII.GetBytes(path);
            held = (nint)NativeMemory.AllocZeroed((nuint)bytes.Length + 1);
            Marshal.Copy(bytes, 0, held, bytes.Length);
            Held[path] = held;
            HeldPointers.Add(held);
        }

        return held;
    }
}
