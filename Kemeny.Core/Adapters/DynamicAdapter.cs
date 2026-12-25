using System.Diagnostics;

namespace Kemeny.Core;

internal sealed record DynamicAdapter(int[,] Weights, UInt128[] Predecessors, int[][] Groups, TimeSpan Preparation)
{
    internal static DynamicAdapter From(PreparedRankings data)
    {
        var pairs = data.Pairs;
        var timer = Stopwatch.StartNew();
        int n = pairs.Votes.GetLength(0);
        var weights = new int[n, n];
        var predecessors = new UInt128[n];
        for (int i = 0; i < n; i++)
        for (int j = 0; j < n; j++)
        {
            weights[i, j] = pairs.Margins[i * n + j];
            if (weights[i, j] > 0) predecessors[j] |= UInt128.One << i;
        }

        int[][] groups = n <= VectorDynamic.MaxGroup ? [Enumerable.Range(0, n).ToArray()] : Components(predecessors);
        return new(weights, predecessors, groups, data.PairTime + pairs.Elapsed + timer.Elapsed);
    }

    // Компоненты сильной связности по взаимной достижимости в графе строгих побед.
    private static int[][] Components(UInt128[] predecessors)
    {
        var reach = (UInt128[])predecessors.Clone();
        for (int k = 0; k < reach.Length; k++)
        for (int i = 0; i < reach.Length; i++)
            if ((reach[i] & (UInt128.One << k)) != 0) reach[i] |= reach[k];

        var groups = new List<int[]>();
        UInt128 assigned = 0;
        for (int i = 0; i < reach.Length; i++)
        {
            if ((assigned & (UInt128.One << i)) != 0) continue;
            var group = new List<int> { i };
            for (int j = i + 1; j < reach.Length; j++)
            {
                if ((reach[i] & (UInt128.One << j)) == 0 || (reach[j] & (UInt128.One << i)) == 0) continue;
                group.Add(j);
                assigned |= UInt128.One << j;
            }
            groups.Add(group.ToArray());
        }
        return groups.ToArray();
    }
}
