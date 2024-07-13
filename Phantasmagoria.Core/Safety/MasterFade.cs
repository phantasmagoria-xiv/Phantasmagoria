namespace Phantasmagoria.Core.Safety;

public sealed class MasterFade(TimeSpan duration)
{
    public float Weight { get; private set; }

    public bool IsFullyOut => Weight <= 0f;

    public void Advance(bool shouldBeLive, TimeSpan elapsed)
    {
        var step = (float)(elapsed.TotalSeconds / duration.TotalSeconds);
        Weight = Math.Clamp(Weight + (shouldBeLive ? step : -step), 0f, 1f);
    }

    public void CutToBlack() => Weight = 0f;
}
