namespace Kemeny.Core;

public sealed record PairCertificate(int First, int Second, int Forward, int Reverse)
{
    public int LowerBound => Math.Min(Forward, Reverse);
}

// Пары индексируем по текущему ответу. x[i,j] = 1, если другой порядок
// разворачивает пару. Его цена равна total + Σ w[i,j] x[i,j].
// Для i < j < k всегда x[i,j] + x[j,k] - x[i,k] >= 0.
// Вычитая такие неравенства с неотрицательными множителями, получаем
// нижнюю границу, даже если подбор множителей прерван до сходимости.
internal static class TriangleProof
{
    private const long Scale = 1L << 20;
    private const int PassLimit = 256;
    private const int ExtendedPasses = 1024;
    private const int PairPassLimit = 128;
    private const int TripleBudget = 4_000_000;

    internal readonly record struct Result(int Bound, int Passes, int Step,
        int ExtraPasses = 0, PairCertificate? Pair = null, RankCertificate? Ranks = null);

    internal static Result Compute(int[] order, ReadOnlySpan<int> weights,
        int total, Accuracy accuracy, CancellationToken token, bool untilProof, IProgress<ProofProgress>? progress)
    {
        int n = order.Length, step = 0;
        var residual = new long[n * n];
        for (int i = 0; i < n; i++)
        for (int j = i + 1; j < n; j++)
        {
            int weight = weights[order[i] * n + order[j]];
            residual[i * n + j] = Scale * weight;
            int b = Math.Abs(weight);
            while (b != 0) (step, b) = (b, step % b);
        }
        if (step == 0) return new(total, 0, 0);

        var multipliers = new long[n * (n - 1) * (n - 2) / 6];
        int best = 0, passes = 0;
        RankCertificate? ranks = null;
        int passLimit = untilProof ? ExtendedPasses : PassLimit;
        while (passes < passLimit)
        {
            token.ThrowIfCancellationRequested();
            passes++;
            bool changed = Sweep(n, residual, multipliers, out long loss);
            int bound = checked(total - (int)(loss / (Scale * step)) * step);
            best = Math.Max(best, bound);
            if (passes % 128 == 0) progress?.Report(new(passes, best));
            if (accuracy.Accepts(total, best)) return new(best, passes, step, Ranks: ranks);
            // На больших наборах пробуем послойную проверку до конца серии
            // проходов. Нужна потеря именно текущей матрицы, а не лучшая.
            if ((untilProof || n > 25) && ranks == null && (passes >= (untilProof ? passLimit : 160) || !changed))
            {
                ranks = RankProof.Check(n, residual, multipliers, loss, Scale, step, total, token, untilProof,
                    progress == null ? null : (states, depth) => progress.Report(new(passes, best, states, depth)));
                if (!ranks.LimitReached) return new(best, passes, step, Ranks: ranks);
            }
            if (!changed) break;
        }
        return CheckPairs(order, residual, multipliers, total, accuracy, new(best, passes, step, Ranks: ranks), token);
    }

    private static bool Sweep(int n, long[] residual, long[] multipliers, out long loss)
    {
        int index = 0;
        bool changed = false;
        checked
        {
            for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
            for (int k = j + 1; k < n; k++)
            {
                int ij = i * n + j, jk = j * n + k, ik = i * n + k;
                // Шаг по одной координате для уменьшения суммы квадратов
                // отрицательных остатков. Множитель остаётся неотрицательным.
                ref long multiplier = ref multipliers[index++];
                long gradient = Math.Min(0, residual[ij]) + Math.Min(0, residual[jk])
                    - Math.Min(0, residual[ik]);
                long delta = Math.Max(-multiplier, gradient / 2);
                if (delta == 0) continue;
                multiplier += delta;
                residual[ij] -= delta;
                residual[jk] -= delta;
                residual[ik] += delta;
                changed = true;
            }
            loss = 0;
            foreach (long value in residual) loss -= Math.Min(0, value);
        }
        return changed;
    }

    // Каждая перестановка либо сохраняет порядок выбранной пары, либо
    // меняет его. Для общей гарантии берём меньшую из двух границ.
    private static Result CheckPairs(int[] order, long[] residual, long[] multipliers,
        int total, Accuracy accuracy, Result result, CancellationToken token)
    {
        int n = order.Length, extra = 0;
        if (multipliers.Length == 0) return result;
        int budget = Math.Min(4096, TripleBudget / multipliers.Length);
        // Сначала проверяем пары с большим потенциальным выигрышем,
        // участвующие в противоречивых тройках. Приоритет не влияет на корректность.
        var conflicts = new int[n * n];
        for (int i = 0; i < n; i++)
        for (int j = i + 1; j < n; j++)
        for (int k = j + 1; k < n; k++)
        {
            if (residual[i * n + j] < 0 && residual[j * n + k] < 0 && residual[i * n + k] > 0)
            {
                conflicts[i * n + j]++;
                conflicts[j * n + k]++;
            }
        }

        var work = new long[residual.Length];
        var factors = new long[multipliers.Length];
        int ConditionalBound(int pair, int reversed)
        {
            // Оба расчёта начинаются с одной безусловной оценки.
            residual.CopyTo(work, 0);
            multipliers.CopyTo(factors, 0);
            int best = result.Bound;
            for (int pass = 0; pass < PairPassLimit && extra < budget; pass++)
            {
                token.ThrowIfCancellationRequested();
                extra++;
                long loss = ConditionalSweep(n, work, factors, pair, reversed, Scale * result.Step / 8);
                int bound = checked(total - (int)(loss / (Scale * result.Step)) * result.Step);
                best = Math.Max(best, bound);
                if (accuracy.Accepts(total, best)) break;
            }
            return best;
        }

        PairCertificate? bestPair = null;
        foreach (int pair in Enumerable.Range(0, residual.Length).Where(p => residual[p] < 0)
                     .OrderBy(p => residual[p] * (1 + conflicts[p])))
        {
            if (extra >= budget) break;
            int forward = ConditionalBound(pair, 0);
            int best = bestPair?.LowerBound ?? result.Bound;
            if (forward <= best) continue;
            int reverse = ConditionalBound(pair, 1);
            if (reverse <= best) continue;
            bestPair = new(order[pair / n], order[pair % n], forward, reverse);
            if (accuracy.Accepts(total, bestPair.LowerBound)) break;
        }
        return result with { ExtraPasses = extra, Pair = bestPair };
    }

    // Для t = x[i,j] + x[j,k] - x[i,k] верны обе границы 0 <= t <= 1.
    // Поэтому можно вычесть λ·t и добавить min(0, λ) при любом знаке λ.
    // Сглаживание управляет только выбором λ. Гарантию считаем по исходным
    // целым коэффициентам, учитывая точное значение фиксированной пары.
    private static long ConditionalSweep(int n, long[] residual, long[] multipliers,
        int pair, int reversed, long smoothing)
    {
        long Direction(int p) => p == pair ? -reversed * smoothing : Math.Clamp(residual[p], -smoothing, 0);
        checked
        {
            long loss = 0;
            int index = 0;
            for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
            for (int k = j + 1; k < n; k++)
            {
                int ij = i * n + j, jk = j * n + k, ik = i * n + k;
                ref long multiplier = ref multipliers[index++];
                long trial = multiplier + (Direction(ij) + Direction(jk) - Direction(ik)) / 2;
                long next = trial >= 0 ? trial : Math.Min(0, trial + smoothing / 2);
                loss -= Math.Min(0, next);
                long delta = next - multiplier;
                if (delta == 0) continue;
                multiplier = next;
                residual[ij] -= delta;
                residual[jk] -= delta;
                residual[ik] += delta;
            }
            for (int p = 0; p < residual.Length; p++)
                loss -= p == pair ? residual[p] * reversed : Math.Min(0, residual[p]);
            return Math.Max(0, loss);
        }
    }
}
