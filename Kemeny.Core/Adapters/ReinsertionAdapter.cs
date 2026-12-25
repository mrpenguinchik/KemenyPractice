namespace Kemeny.Core;

internal sealed record ReinsertionAdapter(PreparedPairs Pairs, Solution Local, Accuracy Accuracy)
{
    internal static ReinsertionAdapter From(PreparedRankings data, Solution local, Accuracy accuracy) =>
        new(data.Pairs, local, accuracy);

    // Смена допуска в окне использует уже посчитанные голоса и результат переносов.
    internal static ReinsertionAdapter From(int[,] ranks, int[,] votes, Solution local, Accuracy accuracy)
    {
        int n = ranks.GetLength(1);
        RankingPreparation.CheckSize(ranks.GetLength(0), n);
        if (local.Order.Length != n || votes.GetLength(0) != n || votes.GetLength(1) != n)
            throw new ArgumentException("Для повторных вставок нужны данные одного набора.");
        return new(RankingPreparation.PreparePairs(ranks, votes), local, accuracy);
    }
}
