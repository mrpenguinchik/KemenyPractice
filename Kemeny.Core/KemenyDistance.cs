namespace Kemeny.Core;

internal static class KemenyDistance
{
    internal static int[,] BetweenExperts(int[,] ranks, CancellationToken cancellationToken)
    {
        int m = ranks.GetLength(0), n = ranks.GetLength(1);
        var distances = new int[m, m];
        for (int a = 0; a < m; a++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int b = 0; b < a; b++)
            {
                int distance = 0;
                for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                    // Голос 0 не противоречит ни одному направлению.
                    if ((ranks[a, i] - ranks[a, j]) * (ranks[b, i] - ranks[b, j]) < 0)
                        distance++;
                distances[a, b] = distances[b, a] = distance;
            }
        }
        return distances;
    }

    internal static Solution Evaluate(int[,] ranks, int[] order, TimeSpan elapsed, TimeSpan foundAt,
        long nodes = 0, bool proven = false)
    {
        var distances = new int[ranks.GetLength(0)];
        for (int e = 0; e < distances.Length; e++)
        for (int i = 0; i < order.Length; i++)
        for (int j = i + 1; j < order.Length; j++)
            if (ranks[e, order[i]] > ranks[e, order[j]])
                distances[e]++;

        return new Solution(order, distances.Sum(), distances, elapsed, foundAt, nodes, proven);
    }
}
