namespace Kemeny.Core;

// Граница по циклам применима ко всем порядкам, включая равные по стоимости.
internal sealed class ReinsertionProof(PreparedPairs data, Accuracy accuracy)
{
    internal int CyclePenalty { get; private set; }
    internal TriangleProof.Result Certificate { get; private set; }

    internal bool CheckCycles(int[] order, int total)
    {
        CyclePenalty = Math.Max(CyclePenalty, PackCycles(order, data.Margins));
        return accuracy.Accepts(total, data.Minimum + CyclePenalty);
    }

    internal void Prove(int[] order, int total, CancellationToken token,
        bool untilProof, IProgress<ProofProgress>? progress)
    {
        Certificate = TriangleProof.Compute(order, data.Margins, total, accuracy, token, untilProof, progress);
    }

    // К каждой обратной дуге j → i подбираем прямые пути i → … → j.
    // В каждом цикле придётся нарушить минимум одну дугу. Вычитаем вес цикла
    // из каждой дуги, чтобы его нельзя было учесть дважды. Даже неполное
    // покрытие даёт корректную добавку к сумме попарных минимумов.
    private static int PackCycles(ReadOnlySpan<int> order, ReadOnlySpan<int> weights)
    {
        int n = order.Length, penalty = 0;
        Span<int> available = stackalloc int[n * n];
        for (int i = 0; i < n; i++)
        for (int j = i + 1; j < n; j++)
            available[i * n + j] = weights[order[i] * n + order[j]];

        for (int distance = 1; distance < n; distance++)
        for (int i = 0; i + distance < n; i++)
        {
            int j = i + distance, need = -available[i * n + j];
            while (need > 0)
            {
                int middle = -1, capacity = 0;
                for (int k = i + 1; k < j; k++)
                {
                    int weight = Math.Min(available[i * n + k], available[k * n + j]);
                    if (weight <= capacity) continue;
                    middle = k;
                    capacity = weight;
                }
                int used;
                if (middle >= 0)
                {
                    used = Math.Min(need, capacity);
                    available[i * n + middle] -= used;
                    available[middle * n + j] -= used;
                }
                else
                {
                    used = TryFourCycle(available, n, i, j, need);
                    // Следующая обратная дуга может иметь подходящий путь.
                    if (used == 0) break;
                }
                penalty += used;
                need -= used;
            }
        }
        return penalty;
    }

    private static int TryFourCycle(Span<int> available, int n, int i, int j, int need)
    {
        for (int a = i + 1; a < j - 1; a++)
        {
            if (available[i * n + a] <= 0) continue;
            for (int b = j - 1; b > a; b--)
            {
                int used = Math.Min(Math.Min(need, available[i * n + a]),
                    Math.Min(available[a * n + b], available[b * n + j]));
                if (used <= 0) continue;
                available[i * n + a] -= used;
                available[a * n + b] -= used;
                available[b * n + j] -= used;
                return used;
            }
        }
        return 0;
    }
}
