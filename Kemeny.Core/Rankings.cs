namespace Kemeny.Core;

public static class Rankings
{
    public const int MaxExperts = 200;
    public const int MaxObjects = 100;
    public const int DefaultProofSeconds = 30;

    public static int[,] Generate(int experts, int objects, int seed)
    {
        RankingPreparation.CheckSize(experts, objects);
        var random = new Random(seed);
        var ranks = new int[experts, objects];
        var row = Enumerable.Range(1, objects).ToArray();
        for (int e = 0; e < experts; e++)
        {
            random.Shuffle(row);
            for (int i = 0; i < objects; i++)
                ranks[e, i] = row[i];
        }
        return ranks;
    }

    public static int[,] GenerateWithTies(int experts, int objects, int seed)
    {
        var ranks = Generate(experts, objects, seed);
        var random = new Random(~seed);
        var groups = new int[objects + 1];
        for (int e = 0; e < experts; e++)
        {
            groups[1] = 1;
            // Объединяем соседние места, сохраняя транзитивность равенства.
            for (int rank = 2; rank <= objects; rank++)
                groups[rank] = random.Next(4) == 0 ? groups[rank - 1] : rank;
            for (int i = 0; i < objects; i++)
                ranks[e, i] = groups[ranks[e, i]];
        }
        return ranks;
    }

    public static Comparison Compare(int[,] ranks, CancellationToken cancellationToken = default,
        IProgress<Comparison>? progress = null, CancellationToken stopEnumeration = default,
        Accuracy accuracy = Accuracy.Exact)
    {
        var data = RankingPreparation.Create(ranks, cancellationToken);
        var estimates = HeuristicResults.Calculate(data, accuracy, cancellationToken);
        var comparison = new ComparisonRun(data, estimates, progress, cancellationToken);
        // ComparisonRun передаёт каждый снимок в ComparisonProof сразу,
        // чтобы показать доказанный минимум до завершения полного перебора.
        return comparison.Run(stopEnumeration);
    }

    public static (Solution Solution, ReinsertionDetails Details) Refine(int[,] ranks, Solution local,
        int[,] votes, Accuracy accuracy, CancellationToken cancellationToken = default,
        bool untilProof = false, IProgress<ProofProgress>? progress = null)
    {
        var input = ReinsertionAdapter.From(ranks, votes, local, accuracy);
        return ReinsertionRun.Run(input, cancellationToken, untilProof, progress);
    }
}
