using System.Diagnostics;

namespace Kemeny.Core;

public sealed record VectorMove(int[] Left, int[] Right, int Gain);

public sealed record VectorDetails(
    int[] NeighborOrder, int NeighborTotal, VectorMove[] AfterNeighbors, VectorMove[] FromBorda,
    bool UsedDirectPath);

internal static class VectorSearch
{
    internal static (Solution Solution, int Swaps, VectorDetails Details) Run(VectorAdapter data)
    {
        var borda = data.Borda;
        var timer = Stopwatch.StartNew();
        var (order, swaps, lastImprovement, vector) = FindOrder(borda.Order, data.Votes, borda.Total, timer);
        var preparation = data.Preparation;
        var elapsed = preparation + timer.Elapsed;
        var foundAt = order.SequenceEqual(borda.Order) ? borda.FoundAt : preparation + lastImprovement;
        return (KemenyDistance.Evaluate(data.Ranks, order, elapsed, foundAt), swaps, vector);
    }

    private static (int[] Order, int Swaps, TimeSpan LastImprovement, VectorDetails Details)
        FindOrder(int[] borda, int[,] votes, int bordaTotal, Stopwatch timer)
    {
        var neighbors = (int[])borda.Clone();
        int swaps = 0, neighborTotal = bordaTotal;
        TimeSpan last = default;
        bool changed;
        do
        {
            changed = false;
            for (int k = 0; k + 1 < neighbors.Length; k++)
            {
                int a = neighbors[k], b = neighbors[k + 1];
                int gain = votes[b, a] - votes[a, b];
                if (gain <= 0) continue;
                (neighbors[k], neighbors[k + 1]) = (b, a);
                neighborTotal -= gain;
                last = timer.Elapsed;
                swaps++;
                changed = true;
            }
        } while (changed);

        // Сохраняем прежний результат и ищем улучшения от него. Альтернативный
        // путь нужен, потому что ранний обмен может закрыть выгодный перенос.
        var best = ImproveBlocks(neighbors, votes, neighborTotal, timer, last);
        var afterNeighbors = best.Moves;
        VectorMove[] fromBorda = [];
        bool direct = false;
        if (swaps > 0)
        {
            var alternative = ImproveBlocks(borda, votes, bordaTotal, timer, default);
            fromBorda = alternative.Moves;
            if (alternative.Total < best.Total)
            {
                best = alternative;
                direct = true;
            }
        }

        var details = new VectorDetails(neighbors, neighborTotal, afterNeighbors, fromBorda, direct);
        return (best.Order, swaps, best.Last, details);
    }

    private static (int[] Order, int Total, TimeSpan Last, VectorMove[] Moves)
        ImproveBlocks(int[] start, int[,] votes, int total, Stopwatch timer, TimeSpan last)
    {
        var order = (int[])start.Clone();
        var moves = new List<VectorMove>();
        int n = order.Length;
        var gains = new int[n];
        while (true)
        {
            int bestGain = 0, begin = 0, split = 0, end = 0;
            // При обмене соседних блоков [a,b) и [b,c] меняются только
            // межблочные пары. Для каждого c накапливаем выигрыш от его
            // переноса перед [a,b), затем суммируем по правому блоку.
            for (int a = 0; a < n - 1; a++)
            {
                Array.Clear(gains);
                for (int b = a + 1; b < n; b++)
                {
                    int x = order[b - 1], gain = 0;
                    for (int c = b; c < n; c++)
                    {
                        int y = order[c];
                        gains[c] += votes[y, x] - votes[x, y];
                        gain += gains[c];
                        if (gain <= bestGain) continue;
                        bestGain = gain;
                        begin = a;
                        split = b;
                        end = c + 1;
                    }
                }
            }
            if (bestGain == 0) return (order, total, last, moves.ToArray());

            var step = new VectorMove(order[begin..split], order[split..end], bestGain);
            step.Right.CopyTo(order, begin);
            step.Left.CopyTo(order, begin + step.Right.Length);
            moves.Add(step);
            total -= bestGain;
            last = timer.Elapsed;
        }
    }
}
