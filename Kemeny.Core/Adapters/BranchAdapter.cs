using System.Diagnostics;

namespace Kemeny.Core;

internal sealed record BranchAdapter(int[] FirstExpert, int[,] Excess, UInt128[] PreferredOver,
    int InitialCost, int PairMinimum, TimeSpan FirstTime, TimeSpan Preparation)
{
    internal static BranchAdapter From(PreparedRankings data)
    {
        int n = data.Ranks.GetLength(1);
        var timer = Stopwatch.StartNew();
        // При равных местах стартовую перестановку дополняем по индексам столбцов.
        var start = Enumerable.Range(0, n).OrderBy(i => data.Ranks[0, i]).ToArray();
        var firstTime = data.PairTime + timer.Elapsed;

        var pairs = data.Pairs;
        var excess = new int[n, n];
        var preferredOver = new UInt128[n];
        foreach (int a in start)
        foreach (int b in start)
        {
            excess[a, b] = Math.Max(0, pairs.Margins[b * n + a]);
            if (excess[a, b] > 0) preferredOver[a] |= UInt128.One << b;
        }
        int cost = 0;
        for (int i = 0; i < n; i++)
        for (int j = i + 1; j < n; j++)
            cost += pairs.Votes[start[j], start[i]];

        return new(start, excess, preferredOver, cost, pairs.Minimum, firstTime,
            data.PairTime + pairs.Elapsed + timer.Elapsed);
    }
}
