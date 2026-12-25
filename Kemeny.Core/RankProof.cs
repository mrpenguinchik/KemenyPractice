using System.Diagnostics;

namespace Kemeny.Core;

public sealed record ProofProgress(int Passes, int LowerBound, long States = 0, int Depth = 0);

public sealed record RankCertificate(long States, int Layers, int PeakWidth, int? Minimum)
{
    public bool LimitReached => Minimum == null;
    internal int[]? Witness { get; init; }
}

// Проверяем существование порядка дешевле total. Бюджет равен разрыву
// до неокруглённой границы минус один шаг цены (в масштабе троек).
internal static class RankProof
{
    private const int StateLimit = 131_072;
    private const int BatchSize = 65_536;
    private readonly record struct Entry(long Left, int Last);
    private readonly record struct Penalty(int Forward, int Reverse, long Value, UInt128 Pair);

    internal static RankCertificate Check(int n, long[] residual, long[] multipliers,
        long loss, long scale, int step, int total, CancellationToken token,
        bool untilProof, Action<long, int>? report, Func<int[], int, bool>? onImprovement = null,
        UInt128[]? successors = null)
    {
        // cost[a,b] — разность цен «a раньше b» и «b раньше a».
        // Минимум из двух цен уже вычтен из бюджета.
        var cost = new long[n * n];
        var penalties = new List<Penalty>[n];
        for (int i = 0; i < n; i++) penalties[i] = [];
        void Add(int first, int a, int b, long value) =>
            penalties[first].Add(new(a * n + b, b * n + a, value, (UInt128.One << a) | (UInt128.One << b)));

        int index = 0;
        for (int i = 0; i < n; i++)
        for (int j = i + 1; j < n; j++)
        {
            cost[i * n + j] = -residual[i * n + j];
            cost[j * n + i] = residual[i * n + j];
            for (int k = j + 1; k < n; k++)
            {
                long value = multipliers[index++];
                if (value == 0) continue;
                // t = xij + xjk - xik равно 1 ровно в порядках ikj, jik и kji.
                if (value > 0)
                {
                    Add(i, k, j, value);
                    Add(j, i, k, value);
                    Add(k, j, i, value);
                }
                else
                {
                    // Для противоположной стороны ограничения платим |value| за 1 − t.
                    Add(i, j, k, -value);
                    Add(j, k, i, -value);
                    Add(k, i, j, -value);
                }
            }
        }

        UInt128 previous = (UInt128.One << n) - 1;
        var layers = new Dictionary<UInt128, Entry>[untilProof ? n : 2];
        layers[0] = new() { [previous] = new(loss - scale * step, -1) };
        long states = 0, slack = -1;
        int peak = 1, deepest = 0;
        int[]? witness = null;
        bool reachedBound = false;
        var timer = Stopwatch.StartNew();

        // В длинном режиме заполненный пакет обрабатывается до конца, пока
        // его родители ещё доступны. Одинаковые маски в разных пакетах
        // могут повториться. Берём максимум по ВСЕМ конечным пакетам.
        bool Explore(int depth)
        {
            var layer = layers[(depth - 1) % layers.Length];
            if (depth == n)
            {
                foreach (var (last, entry) in layer)
                {
                    if (entry.Left <= slack) continue;
                    slack = entry.Left;
                    if (!untilProof) continue;
                    witness ??= new int[n];
                    witness[^1] = (int)UInt128.TrailingZeroCount(last);
                    UInt128 mask = last;
                    for (int i = n - 1; i > 0; i--)
                    {
                        int chosen = layers[i][mask].Last;
                        witness[i - 1] = chosen;
                        mask |= UInt128.One << chosen;
                    }
                    if (onImprovement != null)
                    {
                        // Путь будет перезаписан при улучшении в другом пакете.
                        reachedBound = onImprovement((int[])witness.Clone(), WitnessTotal());
                        if (reachedBound) break;
                    }
                }
                layer.Clear();
                return true;
            }
            var next = layers[depth % layers.Length] ??= new();
            deepest = Math.Max(deepest, depth);
            long scheduled = states + layer.Count;
            foreach (var (set, entry) in layer)
            {
                if ((states++ & 63) == 0)
                {
                    token.ThrowIfCancellationRequested();
                    if (report != null && timer.ElapsedMilliseconds >= 250)
                    {
                        report(states, deepest);
                        timer.Restart();
                    }
                }
                // У активной пары набор уже раскрытых троек определяется только
                // маской. Обновляем общую матрицу по разнице соседних масок.
                for (UInt128 diff = previous ^ set; diff != 0; diff &= diff - 1)
                {
                    int first = (int)UInt128.TrailingZeroCount(diff);
                    int sign = (set & (UInt128.One << first)) == 0 ? 1 : -1;
                    foreach (var p in penalties[first])
                    {
                        cost[p.Forward] += sign * p.Value;
                        cost[p.Reverse] -= sign * p.Value;
                    }
                }
                previous = set;

                // У оптимальной перестановки обмен соседей не может уменьшить цену.
                // Для одной маски любой лучший префикс имеет ту же цену при том же
                // продолжении, поэтому достаточно проверить последнего у сохранённого.
                var candidates = successors != null && entry.Last >= 0 ? set & successors[entry.Last] : set;
                for (UInt128 choices = candidates; choices != 0; choices &= choices - 1)
                {
                    int x = (int)UInt128.TrailingZeroCount(choices);
                    UInt128 rest = set ^ (UInt128.One << x);
                    long left = entry.Left;
                    for (UInt128 bits = rest; bits != 0 && left >= 0; bits &= bits - 1)
                        left -= Math.Max(0, cost[x * n + (int)UInt128.TrailingZeroCount(bits)]);
                    if (left < 0) continue;
                    // Тройка с первым x добавляет штраф к одной ориентации
                    // оставшейся пары. Списываем только прирост её минимума.
                    foreach (var p in penalties[x])
                    {
                        if ((rest & p.Pair) != p.Pair) continue;
                        left -= Math.Min(p.Value, Math.Max(0, cost[p.Reverse]));
                        if (left < 0) break;
                    }
                    if (left < 0) continue;
                    if (next.TryGetValue(rest, out var old))
                    {
                        if (left > old.Left) next[rest] = new(left, x);
                    }
                    else
                    {
                        if (!untilProof && scheduled + next.Count >= StateLimit) return false;
                        next.Add(rest, new(left, x));
                        peak = Math.Max(peak, next.Count);
                    }
                }
                // Завершили все переходы из set. При возврате из рекурсии
                // матрица соответствует previous и обновится для следующей маски.
                if (untilProof && next.Count >= BatchSize)
                {
                    if (!Explore(depth + 1)) return false;
                    if (reachedBound) return true;
                }
            }
            // В коротком режиме буфер нужен через один слой. В длинном
            // предки должны оставаться до восстановления пути из последнего пакета.
            if (!untilProof) layer.Clear();
            bool complete = next.Count == 0 || Explore(depth + 1);
            if (untilProof) layer.Clear();
            return complete;
        }
        if (!Explore(1)) return new(states, deepest, peak, null);
        if (slack < 0) return new(states, deepest, peak, total);
        // При одном оставшемся объекте все штрафы учтены. Остаток равен
        // scale * (total - step - цена порядка). Максимум даёт точную цель.
        return new(states, n - 1, peak, WitnessTotal()) { Witness = witness };

        int WitnessTotal()
        {
            if (slack % (scale * step) != 0)
                throw new InvalidOperationException("Остаток проверки не кратен шагу цены.");
            return checked(total - step - (int)(slack / scale));
        }
    }
}
