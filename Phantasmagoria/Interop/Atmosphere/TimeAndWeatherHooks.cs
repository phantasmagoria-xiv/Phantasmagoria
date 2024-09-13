// Hook shapes ported from Ktisis (GPL-3.0, https://github.com/ktisis-tools/Ktisis).

using Dalamud.Game;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Graphics.Environment;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Environment;

namespace Phantasmagoria.Interop.Atmosphere;

internal sealed unsafe class TimeAndWeatherHooks : IDisposable
{
    private const CapabilityId Capability = CapabilityId.TimeAndWeather;
    private const byte NoWeather = 0;

    private delegate void UpdateEnvironmentTime(nint context);

    private delegate nint UpdateEnvironment(EnvManager* environment, float unknown1, float unknown2);

    private readonly CapabilityRegistry capabilities;
    private readonly EnvironmentDirector director;
    private readonly IPluginLog log;
    private readonly Hook<UpdateEnvironmentTime>? timeHook;
    private readonly Hook<UpdateEnvironment>? environmentHook;
    private float directedDayTime;
    private bool weatherWasDirected;
    private bool faulted;

    public TimeAndWeatherHooks(
        ISigScanner scanner,
        IGameInteropProvider interop,
        CapabilityRegistry capabilities,
        EnvironmentDirector director,
        IPluginLog log)
    {
        this.capabilities = capabilities;
        this.director = director;
        this.log = log;

        var resolved =
            scanner.TryScanText(Signatures.EnvironmentTimeUpdate, out var timeAddress)
            & scanner.TryScanText(Signatures.EnvironmentUpdate, out var environmentAddress);
        if (!resolved)
        {
            capabilities.Report(Capability, CapabilityState.SignatureMissing);
            return;
        }

        timeHook = interop.HookFromAddress<UpdateEnvironmentTime>(timeAddress, DirectTimeAfterGameUpdate);
        environmentHook = interop.HookFromAddress<UpdateEnvironment>(environmentAddress, DirectBeforeEnvironmentUpdate);
        timeHook.Enable();
        environmentHook.Enable();
        capabilities.Report(Capability, CapabilityState.AwaitingSelfTest);
    }

    public byte RealWeather
    {
        get
        {
            var weather = WeatherManager.Instance();
            return weather == null ? (byte)0 : weather->WeatherId;
        }
    }

    public void Dispose()
    {
        timeHook?.Dispose();
        environmentHook?.Dispose();
        RestoreRealWeather();
    }

    private void DirectTimeAfterGameUpdate(nint context)
    {
        timeHook!.Original(context);
        Guarded(() =>
        {
            var environment = EnvManager.Instance();
            if (environment == null)
            {
                return;
            }

            directedDayTime = director.DirectDayTime(environment->DayTimeSeconds);
            environment->DayTimeSeconds = directedDayTime;
        });
    }

    private nint DirectBeforeEnvironmentUpdate(EnvManager* environment, float unknown1, float unknown2)
    {
        Guarded(() =>
        {
            if (director.Target.DayTimeSeconds is not null)
            {
                environment->DayTimeSeconds = directedDayTime;
            }

            DirectWeather(environment);
            capabilities.ConfirmSelfTest(Capability);
        });

        return environmentHook!.Original(environment, unknown1, unknown2);
    }

    private void DirectWeather(EnvManager* environment)
    {
        var real = RealWeather;
        var directed = director.DirectWeather(real);
        var isDirected = directed != real && ZoneOffers(environment, directed);

        if (isDirected)
        {
            environment->ActiveWeather = directed;
        }
        else if (weatherWasDirected || WasLeftBlank(environment, real))
        {
            environment->ActiveWeather = real;
        }

        weatherWasDirected = isDirected;
    }

    private static bool WasLeftBlank(EnvManager* environment, byte real) =>
        environment->ActiveWeather == NoWeather && ZoneOffers(environment, real);

    private static bool ZoneOffers(EnvManager* environment, byte weather) =>
        weather != NoWeather
        && environment->EnvScene != null
        && environment->EnvScene->WeatherIds.Contains(weather);

    private void RestoreRealWeather()
    {
        var environment = EnvManager.Instance();
        if (weatherWasDirected && environment != null)
        {
            environment->ActiveWeather = RealWeather;
        }
    }

    private void Guarded(Action directing)
    {
        if (faulted)
        {
            return;
        }

        try
        {
            directing();
        }
        catch (Exception failure)
        {
            faulted = true;
            capabilities.Report(Capability, CapabilityState.Faulted, failure.Message);
            log.Error(failure, "Time and weather override disabled after a failure inside a hook");
        }
    }
}
