namespace Kemeny.Core;

internal static class ReinsertionRun
{
    private const int AttemptLimit = 128;
    private const int ExtendedLimit = 1024;

    internal static (Solution Solution, ReinsertionDetails Details) Run(
        ReinsertionAdapter input, CancellationToken token,
        bool untilProof = false, IProgress<ProofProgress>? progress = null)
    {
        var (data, local, accuracy) = input;
        token.ThrowIfCancellationRequested();
        if (untilProof && accuracy != Accuracy.Exact)
            throw new ArgumentException("Продолжение доказательства доступно только при допуске 0 %.", nameof(accuracy));

        var search = new ReinsertionSearch(data, local);
        var proof = new ReinsertionProof(data, accuracy);
        int limit = AttemptLimit;
        int? beforeRetry = null;
        int[]? witness = null;
        TimeSpan witnessAt = default;

        // Дешёвая оценка позволяет завершить поиск даже на исходном порядке.
        bool accepted = proof.CheckCycles(search.Order, search.Total);
        if (!accepted) accepted = search.Run(limit, proof.CheckCycles, token);
        if (!accepted) proof.Prove(search.Order, search.Total, token, untilProof, progress);

        // Только доказанный меньший минимум оправдывает продолжение поиска.
        var certificate = proof.Certificate;
        if (certificate.Ranks?.Minimum is int target && !accuracy.Accepts(search.Total, target))
        {
            if (certificate.Ranks.Witness is { } path)
            {
                // Индексы ДП относятся к порядку до продолжения поиска.
                witness = Array.ConvertAll(path, index => search.Order[index]);
                witnessAt = search.Elapsed;
            }
            beforeRetry = search.Total;
            limit = ExtendedLimit;
            accepted = search.Run(limit, (order, total) =>
            {
                proof.CheckCycles(order, total);
                return accuracy.Accepts(total, target);
            }, token);
        }

        token.ThrowIfCancellationRequested();
        bool usedWitness = witness != null && !accepted;
        var order = usedWitness ? witness! : search.Order;
        var foundAt = usedWitness ? witnessAt : search.FoundAt;
        var details = new ReinsertionDetails(search.Attempts, limit, search.BestAttempt,
            search.NeutralRestarts, data.Minimum, proof.CyclePenalty, accuracy,
            certificate.Bound, certificate.Passes, certificate.Step)
        {
            PairProof = certificate.Pair,
            RankProof = certificate.Ranks,
            BeforeRetry = beforeRetry,
            ExtendedProof = untilProof,
            UsedWitness = usedWitness,
            PairPasses = certificate.ExtraPasses
        };

        int n = data.Ranks.GetLength(1);
        if (untilProof && !order.Order().SequenceEqual(Enumerable.Range(0, n)))
            throw new InvalidOperationException("Проверка вернула некорректный порядок.");
        var result = KemenyDistance.Evaluate(data.Ranks, order, search.Elapsed, foundAt);
        if (result.Total > local.Total || details.LowerBound > result.Total ||
            (untilProof && details.LowerBound != result.Total))
            throw new InvalidOperationException("Ошибка проверки суммы повторных вставок.");
        return (result with { Proven = details.LowerBound == result.Total }, details);
    }
}
