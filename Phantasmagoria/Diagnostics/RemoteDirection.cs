using Phantasmagoria.Core.Environment;

namespace Phantasmagoria.Diagnostics;

internal sealed class RemoteDirection
{
    private volatile EnvironmentOverride? held;

    public EnvironmentOverride? Held
    {
        get => held;
        set => held = value;
    }
}
