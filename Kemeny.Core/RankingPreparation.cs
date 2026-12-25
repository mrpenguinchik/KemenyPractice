using System.Diagnostics;

namespace Kemeny.Core;

// После подготовки все алгоритмы только читают эти массивы.
internal sealed record PreparedRankings(PreparedPairs Pairs, TimeSpan PairTime)
{
    internal int[,] Ranks => Pairs.Ranks;
    internal int[,] Votes => Pairs.Votes;
}

internal sealed record PreparedPairs(int[,] Ranks, int[,] Votes, int[] Margins, int Minimum, TimeSpan Elapsed);

internal static class RankingPreparation
{
    internal static PreparedRankings Create(int[,] ranks, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(ranks);
        CheckSize(ranks.GetLength(0), ranks.GetLength(1));
        token.ThrowIfCancellationRequested();
        ValidateExperts(ranks);

        var (votes, pairTime) = CountVotes(ranks);
        return new(PreparePairs(ranks, votes), pairTime);
    }

    // При смене допуска матрица голосов уже есть, остальные данные не нужны.
    internal static PreparedPairs PreparePairs(int[,] ranks, int[,] votes)
    {
        var timer = Stopwatch.StartNew();
        int n = votes.GetLength(0);
        var margins = new int[n * n];
        int minimum = 0;
        for (int i = 0; i < n; i++)
        for (int j = 0; j < n; j++)
        {
            margins[i * n + j] = votes[i, j] - votes[j, i];
            if (i < j) minimum += Math.Min(votes[i, j], votes[j, i]);
        }
        return new(ranks, votes, margins, minimum, timer.Elapsed);
    }

    internal static void CheckSize(int experts, int objects)
    {
        if (experts is < 1 or > Rankings.MaxExperts)
            throw new ArgumentException($"Укажите от 1 до {Rankings.MaxExperts} экспертов.");
        if (objects is < 2 or > Rankings.MaxObjects)
            throw new ArgumentException($"Укажите от 2 до {Rankings.MaxObjects} объектов.");
    }

    private static void ValidateExperts(int[,] ranks)
    {
        int m = ranks.GetLength(0), n = ranks.GetLength(1);
        for (int e = 0; e < m; e++)
        {
            bool hasFirst = false;
            for (int i = 0; i < n; i++)
            {
                int rank = ranks[e, i];
                if (rank < 1 || rank > n)
                    throw new ArgumentException($"Эксперт {e + 1}. Укажите места от 1 до {n}.");
                hasFirst |= rank == 1;
            }
            if (!hasFirst) throw new ArgumentException($"Эксперт {e + 1}. Укажите первое место.");
        }
    }

    private static (int[,] Votes, TimeSpan Elapsed) CountVotes(int[,] ranks)
    {
        int m = ranks.GetLength(0), n = ranks.GetLength(1);
        var timer = Stopwatch.StartNew();
        var votes = new int[n, n];
        for (int e = 0; e < m; e++)
        for (int i = 0; i < n; i++)
        for (int j = i + 1; j < n; j++)
        {
            if (ranks[e, i] < ranks[e, j]) votes[i, j]++;
            else if (ranks[e, i] > ranks[e, j]) votes[j, i]++;
        }
        return (votes, timer.Elapsed);
    }
}
