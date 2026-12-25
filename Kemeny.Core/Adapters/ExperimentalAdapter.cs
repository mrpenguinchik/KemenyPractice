namespace Kemeny.Core;

internal sealed record ExperimentalAdapter(int[,] Ranks, int[,] Votes, int[] Margins,
    Solution Local, TimeSpan Preparation)
{
    internal static ExperimentalAdapter From(PreparedRankings data, Solution local) =>
        new(data.Ranks, data.Votes, data.Pairs.Margins, local, local.Elapsed + data.Pairs.Elapsed);
}
