using System.Diagnostics;

namespace Kemeny.Core;

public sealed record ExperimentalDetails(int Attempts, int Limit, int AcceptedWorse, int BestAttempt,
    int Improvements, int MaxThreshold);

// Экспериментальный режим: те же вырезка и обратная вставка, что и в методе 6,
// но кандидат, ухудшающий текущую сумму в пределах порога, не отбрасывается,
// а становится текущим положением поиска. Лучший ответ при этом хранится отдельно.
internal static class ExperimentalSearch
{
    internal const int AttemptLimit = 256;
    private const uint Seed = 0x5EED1234u;

    internal static (Solution Solution, ExperimentalDetails Details) Run(ExperimentalAdapter data,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var local = data.Local;
        int n = local.Order.Length;
        var weights = data.Margins;

        int bestCost = local.Total, bestAttempt = 0, improvements = 0, worse = 0;
        int maxThreshold = Threshold(local.Total, 0);
        var best = (int[])local.Order.Clone();
        var current = (int[])local.Order.Clone();
        var candidate = new int[n];
        var buffer = new int[n];
        var timer = Stopwatch.StartNew();
        var foundAt = local.FoundAt;
        uint random = Seed;
        int attempts = 0;
        if (local.Total > 0)
        {
            while (attempts < AttemptLimit)
            {
                token.ThrowIfCancellationRequested();
                // Порог линейно спадает к нулю: сначала исследуем далёкие области,
                // затем возвращаемся к обычному спуску.
                int threshold = Threshold(bestCost, attempts);
                attempts++;
                current.CopyTo(candidate, 0);
                ReinsertionSearch.Reinsert(candidate, buffer, weights, ref random);
                ReinsertionSearch.Improve(candidate, buffer, weights, ref random);
                int cost = 0;
                for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                    cost += data.Votes[candidate[j], candidate[i]];
                if (candidate.SequenceEqual(current)) continue;
                if (cost < bestCost)
                {
                    candidate.CopyTo(best, 0);
                    bestCost = cost;
                    bestAttempt = attempts;
                    improvements++;
                    foundAt = data.Preparation + timer.Elapsed;
                    candidate.CopyTo(current, 0);
                }
                else if (cost == bestCost || cost <= bestCost + threshold)
                {
                    if (cost > bestCost) worse++;
                    candidate.CopyTo(current, 0);
                }
            }
        }
        var solution = KemenyDistance.Evaluate(data.Ranks, best, data.Preparation + timer.Elapsed, foundAt, proven: false);
        return (solution, new ExperimentalDetails(attempts, AttemptLimit, worse, bestAttempt,
            improvements, maxThreshold));
    }

    private static int Threshold(int cost, int attempts) => cost <= 0 ? 0 :
        (int)((long)Math.Max(1, cost / 50) * (AttemptLimit - attempts) / AttemptLimit);
}
