using System.Diagnostics;
using System.Numerics;

namespace Kemeny.Core;

public sealed record DpProgress(long Processed, BigInteger Total, int LargestGroup, int Groups,
    TimeSpan Elapsed, string? Unavailable = null);

internal static class VectorDynamic
{
    // 2^25 значений int занимают 128 МиБ. Маски отдельных групп строим
    // только после проверки размера. Для исходного графа используем UInt128.
    internal const int MaxGroup = 25;

    internal static (int[]? Order, DpProgress Progress) Run(DynamicAdapter data,
        CancellationToken token, Action<DpProgress>? report)
    {
        var timer = Stopwatch.StartNew();
        var preparation = data.Preparation;
        var weights = data.Weights;
        var predecessors = data.Predecessors;
        var groups = data.Groups;
        int n = predecessors.Length;
        int largest = groups.Max(g => g.Length);
        var total = groups.Aggregate(BigInteger.Zero, (sum, g) => sum + (BigInteger.One << g.Length) - 1);
        long done = 0, lastUpdate = 0;
        DpProgress Snapshot(string? error = null) =>
            new(done, total, largest, groups.Length, preparation + timer.Elapsed, error);

        token.ThrowIfCancellationRequested();
        if (largest > MaxGroup)
            return (null, Snapshot($"Группа из {largest} объектов превышает предел {MaxGroup}."));

        var tables = new List<GroupTable>();
        foreach (var group in groups)
        {
            GroupTable table;
            try
            {
                table = new GroupTable(group, weights);
            }
            catch (OutOfMemoryException)
            {
                return (null, Snapshot("Не удалось выделить память для таблицы подмножеств."));
            }
            tables.Add(table);
            for (int set = 1; set <= table.Remaining; set++)
            {
                if ((set & 32767) == 0)
                {
                    token.ThrowIfCancellationRequested();
                    if (report != null && timer.ElapsedMilliseconds - lastUpdate >= 200)
                    {
                        timer.Stop();
                        lastUpdate = timer.ElapsedMilliseconds;
                        report(Snapshot() with { Processed = done + set - 1 });
                        timer.Start();
                    }
                }
                table.Calculate(set);
            }
            done += table.Remaining;
        }

        // Между компонентами все строгие предпочтения можно выполнить
        // одновременно. При ничьих их оптимальные порядки могут чередоваться.
        // Берём наименьший допустимый исходный индекс, а не целую группу.
        UInt128 remaining = (UInt128.One << n) - 1;
        var order = new int[n];
        for (int k = 0; k < n; k++)
        {
            token.ThrowIfCancellationRequested();
            int first = n, remove = 0;
            GroupTable? selected = null;
            foreach (var table in tables)
            {
                for (int bits = table.Remaining; bits != 0; bits &= bits - 1)
                {
                    int i = BitOperations.TrailingZeroCount(bits);
                    int x = table.Items[i];
                    if (x >= first) break;
                    if ((predecessors[x] & remaining & ~table.GlobalMask) != 0) continue;
                    if (!table.CanStartWith(i)) continue;
                    first = x;
                    selected = table;
                    remove = 1 << i;
                    break;
                }
            }
            if (selected == null) throw new InvalidOperationException("Не удалось восстановить порядок ДП.");
            order[k] = first;
            selected.Remaining ^= remove;
            remaining ^= UInt128.One << first;
        }
        return (order, Snapshot());
    }

    private sealed class GroupTable
    {
        internal int[] Items { get; }
        internal UInt128 GlobalMask { get; }
        internal int Remaining { get; set; }

        private readonly int[] scores;
        private readonly int[,] low, high;
        private readonly int shift, mask;

        internal GroupTable(int[] items, int[,] weights)
        {
            Items = items;
            GlobalMask = items.Aggregate(UInt128.Zero, (set, i) => set | (UInt128.One << i));
            scores = new int[1 << items.Length];
            Remaining = scores.Length - 1;

            // Две половины маски дают сумму весов любой строки за два обращения
            // к таблицам, без хранения n дополнительных массивов длиной 2^n.
            shift = items.Length / 2;
            mask = (1 << shift) - 1;
            low = Prepare(0, shift);
            high = Prepare(shift, items.Length - shift);

            int[,] Prepare(int offset, int length)
            {
                var sums = new int[items.Length, 1 << length];
                for (int i = 0; i < items.Length; i++)
                for (int bits = 1; bits < (1 << length); bits++)
                {
                    int j = offset + BitOperations.TrailingZeroCount(bits);
                    sums[i, bits] = sums[i, bits & (bits - 1)] + weights[items[i], items[j]];
                }
                return sums;
            }
        }

        private int WithFirst(int set, int i)
        {
            int rest = set ^ (1 << i);
            return scores[rest] + low[i, rest & mask] + high[i, rest >> shift];
        }

        internal void Calculate(int set)
        {
            // F(S) = max по i из S: F(S без i) + сумма W[i,j] по оставшимся j.
            int best = int.MinValue;
            for (int bits = set; bits != 0; bits &= bits - 1)
                best = Math.Max(best, WithFirst(set, BitOperations.TrailingZeroCount(bits)));
            scores[set] = best;
        }

        internal bool CanStartWith(int i) => WithFirst(Remaining, i) == scores[Remaining];
    }
}
