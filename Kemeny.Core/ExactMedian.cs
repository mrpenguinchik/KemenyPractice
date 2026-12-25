using System.Diagnostics;
using System.Numerics;

namespace Kemeny.Core;

internal sealed record EnumerationState(int[] Order, TimeSpan FoundAt, TimeSpan Elapsed,
    BigInteger Count, bool Finished);

internal static class ExactMedian
{
    internal static EnumerationState Enumerate(EnumerationAdapter data,
        CancellationToken stop, Action<EnumerationState>? report)
        => data.UseSmallMask
            ? Enumerate<ulong>(data.Votes, data.PairTime, stop, report)
            : Enumerate<UInt128>(data.Votes, data.PairTime, stop, report);

    // При полном переборе работа с маской повторяется на каждой перестановке.
    // Для небольших задач сохраняем операции с одним машинным словом.
    private static EnumerationState Enumerate<T>(int[,] votes, TimeSpan preparation,
        CancellationToken stop, Action<EnumerationState>? report) where T : unmanaged, IBinaryInteger<T>
    {
        var timer = Stopwatch.StartNew();
        int n = votes.GetLength(0);
        var order = new int[n];
        var best = new int[n];
        int minimum = int.MaxValue;
        TimeSpan foundAt = default;
        long lastUpdate = 0;
        BigInteger count = 0;
        int batch = 0;

        EnumerationState Snapshot(bool finished) => new((int[])best.Clone(), foundAt,
            preparation + timer.Elapsed, count + batch, finished);

        // Обход по индексам. Никаких отсечений, даже если уже достигнута цена 0.
        bool Visit(int slot, T remaining, int cost)
        {
            if (remaining == T.Zero)
            {
                if (cost < minimum)
                {
                    minimum = cost;
                    foundAt = preparation + timer.Elapsed;
                    order.CopyTo(best, 0);
                }
                // BigInteger нужен, поскольку уже 21! не помещается в long.
                if (++batch < 16384 && !stop.IsCancellationRequested) return true;
                count += batch;
                batch = 0;
                if (report != null && timer.ElapsedMilliseconds - lastUpdate >= 250)
                {
                    lastUpdate = timer.ElapsedMilliseconds;
                    timer.Stop();
                    report(Snapshot(false));
                    timer.Start();
                }
                return !stop.IsCancellationRequested;
            }

            for (T bits = remaining; bits != T.Zero; bits &= bits - T.One)
            {
                int first = int.CreateTruncating(T.TrailingZeroCount(bits));
                T rest = remaining ^ (T.One << first);
                order[slot] = first;
                // Для каждого продолжения одинаков вклад пар между first и хвостом.
                int next = cost;
                for (T tail = rest; tail != T.Zero; tail &= tail - T.One)
                    next += votes[int.CreateTruncating(T.TrailingZeroCount(tail)), first];
                if (!Visit(slot + 1, rest, next)) return false;
            }
            return true;
        }

        bool finished = Visit(0, (T.One << n) - T.One, 0);
        return Snapshot(finished);
    }
}
