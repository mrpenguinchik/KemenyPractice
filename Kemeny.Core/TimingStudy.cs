namespace Kemeny.Core;

public enum TimingStatus { Completed, TimedOut, Unavailable }

public sealed record TimingSample(TimingStatus Status, TimeSpan? FoundAt, TimeSpan? Elapsed,
    int? Total, bool Proven, string? Reason = null)
{
    public int? LowerBound { get; init; }
    public TimeSpan? StoppedAt { get; init; }
    internal static TimingSample From(Solution s) =>
        new(TimingStatus.Completed, s.FoundAt, s.Elapsed, s.Total, s.Proven);
}

public static class TimingStudy
{
    // Алгоритмы идут последовательно. На каждой таблице пробуем все методы,
    // включая размеры, на которых предыдущий запуск не успел завершиться.
    public static TimingSample[] Measure(int experts, int objects, int seed, int limitMs,
        Accuracy accuracy, CancellationToken token = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limitMs);
        token.ThrowIfCancellationRequested();
        var ranks = Rankings.Generate(experts, objects, seed);
        var data = RankingPreparation.Create(ranks, token);
        var estimates = HeuristicResults.Calculate(data, accuracy, token);
        int? optimum = null;

        // Запускаем последовательно, выдаём результаты в порядке строк интерфейса.
        var exact = RunTimed(MeasureEnumeration);
        var branch = RunTimed(MeasureBranchAndBound);
        var dynamic = RunTimed(MeasureDynamicProgramming);
        var experimental = RunTimed(MeasureExperimental);
        token.ThrowIfCancellationRequested();
        return [exact, TimingSample.From(estimates.Borda), TimingSample.From(estimates.Local), branch, dynamic,
            TimingSample.From(estimates.Reinserted), experimental];

        TimingSample Completed(int[] order, TimeSpan elapsed, TimeSpan found)
        {
            var solution = KemenyDistance.Evaluate(data.Ranks, order, elapsed, found, proven: true);
            optimum ??= solution.Total;
            if (solution.Total != optimum || optimum < estimates.Reinsertion.LowerBound || optimum > estimates.Reinserted.Total)
                throw new InvalidOperationException("Результаты методов противоречат друг другу.");
            return TimingSample.From(solution);
        }

        TimingSample Timeout() => new(TimingStatus.TimedOut, null, null, null, false,
            $"Истёк лимит поиска {limitMs} мс.");

        TimingSample RunTimed(Func<CancellationToken, TimingSample> run)
        {
            token.ThrowIfCancellationRequested();
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            stop.CancelAfter(limitMs);
            try
            {
                return run(stop.Token);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested && !token.IsCancellationRequested)
            {
                return Timeout();
            }
        }

        TimingSample MeasureEnumeration(CancellationToken stop)
        {
            var result = ExactMedian.Enumerate(EnumerationAdapter.From(data), stop, null);
            return result.Finished ? Completed(result.Order, result.Elapsed, result.FoundAt) : Timeout();
        }

        TimingSample MeasureBranchAndBound(CancellationToken stop)
        {
            var result = BranchSearch.Run(BranchAdapter.From(data), stop, null);
            return Completed(result.Order, result.Elapsed, result.FoundAt);
        }

        TimingSample MeasureDynamicProgramming(CancellationToken stop)
        {
            var (order, dp) = VectorDynamic.Run(DynamicAdapter.From(data), stop, null);
            return order == null
                ? new(TimingStatus.Unavailable, null, null, null, false, dp.Unavailable)
                : Completed(order, dp.Elapsed, dp.Elapsed);
        }

        TimingSample MeasureExperimental(CancellationToken stop)
        {
            var (solution, _) = ExperimentalSearch.Run(ExperimentalAdapter.From(data, estimates.Local), stop);
            if (optimum is int exactMinimum && solution.Total < exactMinimum)
                throw new InvalidOperationException("Эксперимент противоречит точному минимуму.");
            return TimingSample.From(solution);
        }
    }
}
