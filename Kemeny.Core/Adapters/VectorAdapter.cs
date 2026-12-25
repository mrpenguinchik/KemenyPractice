namespace Kemeny.Core;

internal sealed record VectorAdapter(int[,] Ranks, int[,] Votes, Solution Borda, TimeSpan Preparation)
{
    internal static VectorAdapter From(PreparedRankings data, Solution borda) =>
        new(data.Ranks, data.Votes, borda, borda.Elapsed + data.PairTime);
}
