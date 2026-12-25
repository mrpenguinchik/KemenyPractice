using System.Diagnostics;

namespace Kemeny.Core;

internal static class BordaSearch
{
    internal static Solution Run(BordaAdapter data)
    {
        var timer = Stopwatch.StartNew();
        // При равенстве сохраняем исходный порядок объектов.
        var order = Enumerable.Range(0, data.MeanRanks.Length).OrderBy(i => data.MeanRanks[i]).ToArray();
        var elapsed = data.MeanTime + timer.Elapsed;
        return KemenyDistance.Evaluate(data.Ranks, order, elapsed, elapsed);
    }
}
