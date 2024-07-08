namespace Phantasmagoria.Core.Safety;

public sealed class PanicLatch
{
    private volatile bool engaged;

    public bool IsEngaged => engaged;

    public void Engage() => engaged = true;

    public void Release() => engaged = false;
}
