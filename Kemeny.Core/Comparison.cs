using System.Numerics;

namespace Kemeny.Core;

// Во входной матрице хранятся места от 1. В Order — индексы объектов от 0.
public sealed record Solution(int[] Order, int Total, int[] Distances, TimeSpan Elapsed,
    TimeSpan FoundAt, long Nodes = 0, bool Proven = false);

public sealed record Comparison(
    Solution Exact, Solution Borda, Solution Local, Solution Branch, int Swaps, VectorDetails Vector,
    double[] MeanRanks, int[,] Votes, int[,] ExpertDistances, int LowerBound,
    BigInteger PermutationsChecked, BigInteger PermutationCount, bool EnumerationStopped)
{
    public BranchDetails? BranchDetails { get; init; }
    public Solution? Dynamic { get; init; }
    public DpProgress? Dp { get; init; }
    public required Solution Reinserted { get; init; }
    public required ReinsertionDetails Reinsertion { get; init; }
    public Solution? Experimental { get; init; }
    public ExperimentalDetails? ExperimentalDetails { get; init; }

    // При смене допуска на той же таблице сохраняем уже установленные границы.
    public int PriorLowerBound { get; init; }
    public int PriorUpperBound { get; init; } = int.MaxValue;

    // Окно обновляет результаты через with, поэтому границы считаем для текущего снимка.
    internal ComparisonProof Proof => new(this);
    public Solution? ExactReference => Proof.ExactReference;
    public int BestLowerBound => Proof.LowerBound;
    public int BestUpperBound => Proof.UpperBound;
    public int? Minimum => Proof.Minimum;
}
