using Phantasmagoria.Core.Environment;

namespace Phantasmagoria.Diagnostics;

// An environment set from outside the studio while developing. A release build never holds one.
internal sealed class RemoteDirection
{
    public EnvironmentOverride? Held => null;
}
