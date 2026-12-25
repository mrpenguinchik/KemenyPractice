namespace Kemeny.Core;

// Общая последовательность для главного окна и графиков.
internal sealed record HeuristicResults(double[] MeanRanks, Solution Borda, Solution Local, int Swaps, VectorDetails Vector,
    Solution Reinserted, ReinsertionDetails Reinsertion)
{
    internal static HeuristicResults Calculate(PreparedRankings data, Accuracy accuracy, CancellationToken token)
    {
        var bordaInput = BordaAdapter.From(data);
        var borda = BordaSearch.Run(bordaInput);

        var (local, swaps, vector) = VectorSearch.Run(VectorAdapter.From(data, borda));

        var insertionInput = ReinsertionAdapter.From(data, local, accuracy);
        var (reinserted, details) = ReinsertionRun.Run(insertionInput, token);
        return new(bordaInput.MeanRanks, borda, local, swaps, vector, reinserted, details);
    }
}
