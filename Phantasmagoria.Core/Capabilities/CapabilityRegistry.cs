using System.Collections.Concurrent;

namespace Phantasmagoria.Core.Capabilities;

public sealed class CapabilityRegistry
{
    private readonly ConcurrentDictionary<CapabilityId, CapabilityStatus> statuses = new();

    public IReadOnlyCollection<CapabilityStatus> All =>
        Enum.GetValues<CapabilityId>().Select(StatusOf).ToArray();

    public CapabilityStatus StatusOf(CapabilityId id) =>
        statuses.GetValueOrDefault(id) ?? new CapabilityStatus(id, CapabilityState.Unresolved);

    public bool IsUsable(CapabilityId id) => StatusOf(id).IsUsable;

    public void Report(CapabilityId id, CapabilityState state, string? detail = null) =>
        statuses[id] = new CapabilityStatus(id, state, detail);

    public void ConfirmSelfTest(CapabilityId id)
    {
        if (StatusOf(id).State == CapabilityState.AwaitingSelfTest)
        {
            Report(id, CapabilityState.Available);
        }
    }
}
