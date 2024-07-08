namespace Phantasmagoria.Core.Capabilities;

public sealed record CapabilityStatus(CapabilityId Id, CapabilityState State, string? Detail = null)
{
    public bool IsUsable => State is CapabilityState.Available or CapabilityState.AwaitingSelfTest;
}
