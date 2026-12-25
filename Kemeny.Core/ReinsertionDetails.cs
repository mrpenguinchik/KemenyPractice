namespace Kemeny.Core;

// Единица допуска — сотая доля процента.
public enum Accuracy { Exact = 0, HundredthPercent = 1, TenthPercent = 10, OnePercent = 100 }

public static class AccuracyExtensions
{
    public static bool Accepts(this Accuracy accuracy, int total, int lowerBound)
    {
        if (!Enum.IsDefined(accuracy)) throw new ArgumentOutOfRangeException(nameof(accuracy));
        if (lowerBound < 0 || lowerBound > total) throw new ArgumentOutOfRangeException(nameof(lowerBound));
        return (total - lowerBound) * 10_000L <= (long)accuracy * lowerBound;
    }
}

public sealed record ReinsertionDetails(int Attempts, int Limit, int BestAttempt, int NeutralRestarts,
    int PairMinimum, int CyclePenalty, Accuracy Accuracy, int TriangleBound, int ProofPasses, int CostStep)
{
    public PairCertificate? PairProof { get; init; }
    public RankCertificate? RankProof { get; init; }
    public int? BeforeRetry { get; init; }
    public bool ExtendedProof { get; init; }
    public bool UsedWitness { get; init; }
    public int PairPasses { get; init; }
    public int LowerBound => RankProof?.Minimum ??
        Math.Max(PairMinimum + CyclePenalty, Math.Max(TriangleBound, PairProof?.LowerBound ?? 0));
}
