using System.Diagnostics;
using System.Numerics;

namespace Kemeny.Core;

public sealed record BranchCut(int[] Prefix, int Bound, int BestAtCut);

public sealed record BranchDetails(int InitialCost, int PairMinimum, int CyclePenalty,
    int[] FirstImprovements, int ImprovementCount, BranchCut? Cut, long? ProofNodes);

internal sealed record SearchState(int[] Order, TimeSpan FoundAt, TimeSpan Elapsed,
    long Nodes, int LowerBound, bool Finished, BranchDetails Details);

// Стартовый порядок задаёт начальную верхнюю границу и приоритет обхода.
internal static class BranchSearch
{
    internal static SearchState Run(BranchAdapter data,
        CancellationToken token, Action<SearchState>? report)
    {
        var timer = Stopwatch.StartNew();
        var start = data.FirstExpert;
        var preparation = data.Preparation;
        int n = start.Length;
        int[] best = start;
        int bestCost = data.InitialCost, lowerBound = data.PairMinimum;
        var excess = data.Excess;
        var preferredOver = data.PreferredOver;

        int initialCost = bestCost, pairMinimum = lowerBound;
        // В каждом цикле большинства из трёх объектов хоть одна пара будет
        // нарушена. Разделяем вес дуг между циклами, чтобы не учесть его дважды.
        var cycles = Enumerable.Range(0, n).Select(_ => new List<(UInt128 Mask, int Weight)>()).ToArray();
        var available = (int[,])excess.Clone();
        for (int i = 0; i < n; i++)
        for (int j = i + 1; j < n; j++)
        for (int k = i + 1; k < n; k++)
        {
            int a = available[i, j] > 0 ? j : k;
            int b = a == j ? k : j;
            int weight = Math.Min(available[i, a], Math.Min(available[a, b], available[b, i]));
            if (weight == 0) continue;
            available[i, a] -= weight;
            available[a, b] -= weight;
            available[b, i] -= weight;
            lowerBound += weight;
            UInt128 mask = (UInt128.One << i) | (UInt128.One << j) | (UInt128.One << k);
            cycles[i].Add((mask, weight));
            cycles[j].Add((mask, weight));
            cycles[k].Add((mask, weight));
        }

        var foundAt = data.FirstTime;
        long nodes = 0, lastUpdate = 0;
        long? proofNodes = null;
        BranchCut? cut = null;
        var improvements = new List<int>(6);
        int improvementCount = 0;
        var order = new int[n];
        var seen = new Dictionary<UInt128, int>();
        var priority = start;
        bool selecting = false, selected = false;
        bool Prune(int bound) => selecting ? selected || bound > bestCost : bound >= bestCost;
        SearchState Snapshot(bool finished) => new(best, foundAt, preparation + timer.Elapsed,
            nodes, selecting ? bestCost : lowerBound, finished,
            new BranchDetails(initialCost, pairMinimum, lowerBound - pairMinimum,
                improvements.ToArray(), improvementCount, cut, proofNodes));

        void Report()
        {
            if (report == null) return;
            timer.Stop();
            report(Snapshot(false));
            timer.Start();
        }

        void Visit(int depth, UInt128 remaining, int bound)
        {
            if ((++nodes & 2047) == 0)
            {
                token.ThrowIfCancellationRequested();
                if (report != null && timer.ElapsedMilliseconds - lastUpdate >= 350)
                {
                    lastUpdate = timer.ElapsedMilliseconds;
                    Report();
                }
            }
            if (Prune(bound)) return;
            if (remaining == 0)
            {
                best = (int[])order.Clone();
                if (selecting) selected = true;
                else
                {
                    bestCost = bound;
                    foundAt = preparation + timer.Elapsed;
                    improvementCount++;
                    if (improvements.Count < 6) improvements.Add(bound);
                }
                return;
            }

            // При одном и том же остатке хвосты одинаковы. Ограничиваем только
            // размер кеша, после заполнения продолжаем точный поиск без новых записей.
            bool known = seen.TryGetValue(remaining, out int previous);
            if (known && previous <= bound) return;
            if (known || seen.Count < 500_000) seen[remaining] = bound;

            // Если никто в хвосте не побеждает x, перенос x в начало хвоста
            // не увеличивает стоимость. Достаточно исследовать этот вариант.
            // При выборе среди равных решений пропускать ничьи нельзя.
            if (!selecting)
            {
                foreach (int x in start)
                {
                    UInt128 bit = UInt128.One << x;
                    if ((remaining & bit) == 0 || (preferredOver[x] & remaining) != 0) continue;
                    order[depth] = x;
                    Visit(depth + 1, remaining ^ bit, bound);
                    return;
                }
            }

            foreach (int x in priority)
            {
                if (Prune(bound)) break;
                UInt128 bit = UInt128.One << x;
                if ((remaining & bit) == 0) continue;
                UInt128 rest = remaining ^ bit;
                int next = bound;
                // Для пар с x теперь известна фактическая цена. Снимаем
                // надбавки за циклы, которые перестают целиком лежать в хвосте.
                foreach (var (mask, weight) in cycles[x])
                    if ((remaining & mask) == mask) next -= weight;
                for (UInt128 bits = rest; bits != 0; bits &= bits - 1)
                    next += excess[x, (int)UInt128.TrailingZeroCount(bits)];
                order[depth] = x;
                if (Prune(next))
                {
                    // Запоминаем короткий реальный пример из поиска минимума.
                    // При выборе среди ничьих правило отсечения другое.
                    if (!selecting && (cut == null || depth + 1 < cut.Prefix.Length))
                        cut = new BranchCut(order[..(depth + 1)], next, bestCost);
                    continue;
                }
                Visit(depth + 1, rest, next);
            }
        }

        token.ThrowIfCancellationRequested();
        Report();
        try
        {
            Visit(0, (UInt128.One << n) - 1, lowerBound);
            proofNodes = nodes;
            // Восстанавливаем первый оптимум по индексам столбцов,
            // используя только собственный доказанный минимум.
            selecting = true;
            priority = Enumerable.Range(0, n).ToArray();
            seen.Clear();
            Visit(0, (UInt128.One << n) - 1, lowerBound);
            if (!selected) throw new InvalidOperationException("Не удалось восстановить оптимальный порядок.");
        }
        catch (OperationCanceledException)
        {
            Report();
            throw;
        }
        return Snapshot(true);
    }
}
