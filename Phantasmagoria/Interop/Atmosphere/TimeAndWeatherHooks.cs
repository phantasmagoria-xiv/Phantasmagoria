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

    private delegate void TimeUpdate(nint environment);

    private delegate nint EnvironmentUpdate(EnvManager* environment, float first, float second);

    private readonly CapabilityRegistry capabilities;
    private readonly EnvironmentDirector director;
    private readonly IPluginLog log;
    private readonly Hook<TimeUpdate>? timeHook;
    private readonly Hook<EnvironmentUpdate>? updateHook;
    private float directedDayTime;
    private bool hasDirectedDayTime;
    private bool showingDirectedWeather;
    private bool confirmed;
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

        if (!scanner.TryScanText(Signatures.EnvironmentTimeUpdate, out var timeAddress)
            || !scanner.TryScanText(Signatures.EnvironmentUpdate, out var updateAddress))
        {
            capabilities.Report(Capability, CapabilityState.SignatureMissing);
            return;
        }

        timeHook = interop.HookFromAddress<TimeUpdate>(timeAddress, AfterTimeUpdate);
        updateHook = interop.HookFromAddress<EnvironmentUpdate>(updateAddress, BeforeEnvironmentUpdate);
        timeHook.Enable();
        updateHook.Enable();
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
        updateHook?.Dispose();

        if (showingDirectedWeather)
        {
            var environment = EnvManager.Instance();
            if (environment != null)
            {
                environment->ActiveWeather = RealWeather;
            }

            showingDirectedWeather = false;
        }
    }

    private void AfterTimeUpdate(nint environment)
    {
        timeHook!.Original(environment);
        if (faulted)
        {
            return;
        }

        try
        {
            DirectTime();
        }
        catch (Exception failure)
        {
            Fault(failure);
        }
    }

    private nint BeforeEnvironmentUpdate(EnvManager* environment, float first, float second)
    {
        if (!faulted)
        {
            try
            {
                SettleBeforeUpdate(environment);
            }
            catch (Exception failure)
            {
                Fault(failure);
            }
        }

        return updateHook!.Original(environment, first, second);
    }

    private void DirectTime()
    {
        var environment = EnvManager.Instance();
        if (environment == null)
        {
            return;
        }

        directedDayTime = director.DirectDayTime(environment->DayTimeSeconds);
        hasDirectedDayTime = true;
        environment->DayTimeSeconds = directedDayTime;
    }

    private void SettleBeforeUpdate(EnvManager* environment)
    {
        if (environment == null)
        {
            return;
        }

        if (director.DirectsTheHour && hasDirectedDayTime)
        {
            environment->DayTimeSeconds = directedDayTime;
        }

        SettleWeather(environment);

        if (!confirmed)
        {
            confirmed = true;
            capabilities.ConfirmSelfTest(Capability);
        }
    }

    private void SettleWeather(EnvManager* environment)
    {
        var real = RealWeather;
        var wanted = director.DirectWeather(real);

        if (wanted != real && SceneOffers(environment, wanted))
        {
            environment->ActiveWeather = wanted;
            showingDirectedWeather = true;
            return;
        }

        if (showingDirectedWeather || (environment->ActiveWeather == 0 && SceneOffers(environment, real)))
        {
            environment->ActiveWeather = real;
        }

        showingDirectedWeather = false;
    }

    private static bool SceneOffers(EnvManager* environment, byte weather)
    {
        var scene = environment->EnvScene;
        return weather != 0 && scene != null && scene->WeatherIds.Contains(weather);
    }

    private void Fault(Exception failure)
    {
        faulted = true;
        capabilities.Report(Capability, CapabilityState.Faulted, failure.Message);
        log.Error(failure, "Time and weather direction disabled after a failure inside the hook");
    }
}
