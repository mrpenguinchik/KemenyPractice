using System.Diagnostics;

namespace Kemeny.Core;

internal sealed record BordaAdapter(int[,] Ranks, double[] MeanRanks, TimeSpan MeanTime)
{
    internal static BordaAdapter From(PreparedRankings data)
    {
        var ranks = data.Ranks;
        int m = ranks.GetLength(0), n = ranks.GetLength(1);
        var timer = Stopwatch.StartNew();
        var means = new double[n];
        // У группы из k равных объектов после p лучших среднее место p + (k + 1)/2.
        // И плотная запись 1, 1, 2, и запись с пропуском 1, 1, 3 дают те же места.
        var counts = new int[n + 1];
        var positions = new double[n + 1];
        for (int e = 0; e < m; e++)
        {
            Array.Clear(counts);
            for (int i = 0; i < n; i++) counts[ranks[e, i]]++;
            int ahead = 0;
            for (int rank = 1; rank <= n; rank++)
            {
                positions[rank] = ahead + (counts[rank] + 1) / 2.0;
                ahead += counts[rank];
            }
            for (int i = 0; i < n; i++) means[i] += positions[ranks[e, i]];
        }
        for (int i = 0; i < n; i++) means[i] /= m;
        return new(ranks, means, timer.Elapsed);
    }
}
