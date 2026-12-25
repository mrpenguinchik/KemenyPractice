using System.Diagnostics;

namespace Kemeny.Core;

// Один экземпляр сохраняет состояние между основным поиском и продолжением.
internal sealed class ReinsertionSearch(PreparedPairs data, Solution local)
{
    private readonly Stopwatch timer = Stopwatch.StartNew();
    private readonly int[] start = (int[])local.Order.Clone();
    private uint random = 906879;

    internal int[] Order { get; } = (int[])local.Order.Clone();
    internal int Total { get; private set; } = local.Total;
    internal int Attempts { get; private set; }
    internal int BestAttempt { get; private set; }
    internal int NeutralRestarts { get; private set; }
    internal TimeSpan FoundAt { get; private set; } = local.FoundAt;
    internal TimeSpan Elapsed => local.Elapsed + data.Elapsed + timer.Elapsed;

    internal bool Run(int limit, Func<int[], int, bool> shouldStop, CancellationToken token)
    {
        int n = Order.Length;
        Span<int> candidate = stackalloc int[n];
        Span<int> buffer = stackalloc int[n];
        while (Attempts < limit)
        {
            token.ThrowIfCancellationRequested();
            Attempts++;
            start.CopyTo(candidate);
            Reinsert(candidate, buffer, data.Margins, ref random);
            Improve(candidate, buffer, data.Margins, ref random);
            int cost = 0;
            for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
                cost += data.Votes[candidate[j], candidate[i]];

            if (cost > Total || candidate.SequenceEqual(start)) continue;
            if (cost < Total)
            {
                candidate.CopyTo(Order);
                Total = cost;
                BestAttempt = Attempts;
                FoundAt = Elapsed;
            }
            else NeutralRestarts++;

            // При ничьей продолжаем с другого порядка, сохраняя первый ответ.
            candidate.CopyTo(start);
            if (shouldStop(start, Total)) return true;
        }
        return false;
    }

    // xorshift32 с локальным состоянием. При равных выигрышах исследуем обе возможности.
    private static uint Next(ref uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return state;
    }

    private static bool Prefer(int gain, int best, ref uint random) =>
        gain > best || (gain == best && (Next(ref random) & 1) == 0);

    internal static void Reinsert(Span<int> order, Span<int> removed, ReadOnlySpan<int> weights, ref uint random)
    {
        int n = order.Length;
        int keep = n - 2 - (int)(Next(ref random) % (n - 1));
        for (int i = n - 1; i >= keep; i--)
        {
            int index = (int)(Next(ref random) % (i + 1));
            removed[i] = order[index];
            order[(index + 1)..(i + 1)].CopyTo(order[index..]);
        }
        for (int i = keep; i < n; i++)
        {
            // Относительно вставки в начало проходим каждую пару ровно раз.
            int x = removed[i], row = x * n, gain = 0, best = 0, at = 0;
            for (int j = 0; j < i; j++)
            {
                gain -= weights[row + order[j]];
                if (!Prefer(gain, best, ref random)) continue;
                best = gain;
                at = j + 1;
            }
            order[at..i].CopyTo(order[(at + 1)..]);
            order[at] = x;
        }
    }

    internal static void Improve(Span<int> order, Span<int> passOrder, ReadOnlySpan<int> weights, ref uint random)
    {
        int n = order.Length;
        for (int pass = 0; pass < 5; pass++)
        {
            order.CopyTo(passOrder);
            bool improved = false;
            for (int t = 0; t < n; t++)
            {
                int x = passOrder[pass % 2 == 0 ? t : n - 1 - t];
                int row = x * n, index = order.IndexOf(x), at = index, gain = 0, best = 0;
                for (int j = index + 1; j < n; j++)
                {
                    gain -= weights[row + order[j]];
                    if (!Prefer(gain, best, ref random)) continue;
                    best = gain;
                    at = j;
                }
                gain = 0;
                for (int j = index - 1; j >= 0; j--)
                {
                    gain += weights[row + order[j]];
                    if (!Prefer(gain, best, ref random)) continue;
                    best = gain;
                    at = j;
                }
                if (at == index) continue;
                if (at < index) order[at..index].CopyTo(order[(at + 1)..]);
                else order[(index + 1)..(at + 1)].CopyTo(order[index..]);
                order[at] = x;
                improved |= best > 0;
            }
            if (!improved) break;
        }
    }
}
