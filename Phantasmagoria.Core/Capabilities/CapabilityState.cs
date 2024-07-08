namespace Phantasmagoria.Core.Capabilities;

public enum CapabilityState
{
    Unresolved,
    SignatureMissing,
    AwaitingSelfTest,
    Available,
    Faulted,
}
