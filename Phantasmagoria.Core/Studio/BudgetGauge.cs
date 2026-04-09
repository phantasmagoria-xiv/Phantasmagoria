namespace Phantasmagoria.Core.Studio;

public enum BudgetLevel
{
    Roomy,
    NearlyFull,
    Full,
}

public readonly record struct BudgetGauge(int Used, int Limit)
{
    private const float NearlyFullFrom = 0.8f;

    public float Fraction => Limit <= 0 ? 1f : Math.Clamp(Used / (float)Limit, 0f, 1f);

    public int Remaining => Math.Max(Limit - Used, 0);

    public BudgetLevel Level => Used >= Limit ? BudgetLevel.Full : Fraction >= NearlyFullFrom ? BudgetLevel.NearlyFull : BudgetLevel.Roomy;

    public string Describe(string noun) => Level == BudgetLevel.Full
        ? $"{Used} of {Limit} {noun}: the stage holds no more."
        : $"{Used} of {Limit} {noun}. Room for {Remaining} more.";
}
