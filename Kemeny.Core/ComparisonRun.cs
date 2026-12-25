namespace Kemeny.Core;

// Один запуск главного окна. Алгоритмы читают общие данные и публикуют
// независимые результаты. Только сборка снимка требует блокировки.
internal sealed class ComparisonRun
{
    private readonly PreparedRankings data;
    private readonly HeuristicResults estimates;
    private readonly IProgress<Comparison>? progress;
    private readonly CancellationToken cancellationToken;
    private readonly EnumerationAdapter enumeration;
    private readonly BranchAdapter branchInput;
    private readonly object gate = new();
    private Comparison current;

    internal ComparisonRun(PreparedRankings data, HeuristicResults estimates,
        IProgress<Comparison>? progress, CancellationToken cancellationToken)
    {
        this.data = data;
        this.estimates = estimates;
        this.progress = progress;
        this.cancellationToken = cancellationToken;

        // Те же стартовые порядки нужны окну до первого отчёта алгоритмов.
        enumeration = EnumerationAdapter.From(data);
        branchInput = BranchAdapter.From(data);
        current = InitialSnapshot();
    }

    internal Comparison Run(CancellationToken stopEnumeration)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stopEnumeration);
        Parallel.Invoke(new ParallelOptions { CancellationToken = cancellationToken },
            () => RunEnumeration(stop.Token), // 1. Полный перебор
            RunBranchAndBound,                 // 4. Ветви и границы
            RunDynamicProgramming,             // 5. Векторное ДП
            RunExperimental);                  // 7. Поиск с ухудшениями

        cancellationToken.ThrowIfCancellationRequested();
        return current;
    }

    private Comparison InitialSnapshot()
    {
        var distances = KemenyDistance.BetweenExperts(data.Ranks, cancellationToken);
        var branch = KemenyDistance.Evaluate(data.Ranks, branchInput.FirstExpert,
            branchInput.FirstTime, branchInput.FirstTime);
        var first = KemenyDistance.Evaluate(data.Ranks, enumeration.InitialOrder,
            enumeration.PairTime, enumeration.PairTime);
        return new Comparison(first, estimates.Borda, estimates.Local, branch, estimates.Swaps, estimates.Vector,
            estimates.MeanRanks, data.Votes, distances, LowerBound: 0, PermutationsChecked: 0,
            PermutationCount: enumeration.PermutationCount, EnumerationStopped: false)
        {
            Reinserted = estimates.Reinserted,
            Reinsertion = estimates.Reinsertion
        };
    }

    private void RunEnumeration(CancellationToken stop)
    {
        var total = current.PermutationCount;
        var result = ExactMedian.Enumerate(enumeration, stop,
            progress == null ? null : Publish);
        Publish(result);

        void Publish(EnumerationState state)
        {
            bool completed = state.Count == total;
            if (state.Finished && !completed)
                throw new InvalidOperationException("Число проверенных перестановок не равно n!.");
            var solution = KemenyDistance.Evaluate(data.Ranks, state.Order,
                elapsed: state.Elapsed, foundAt: state.FoundAt, proven: completed);
            Update(snapshot => snapshot with
            {
                Exact = solution,
                PermutationsChecked = state.Count,
                EnumerationStopped = !completed && stop.IsCancellationRequested
            });
        }
    }

    private void RunBranchAndBound()
    {
        var result = BranchSearch.Run(branchInput,
            cancellationToken, progress == null ? null : Publish);
        Publish(result);

        void Publish(SearchState state)
        {
            var solution = KemenyDistance.Evaluate(data.Ranks, state.Order,
                elapsed: state.Elapsed, foundAt: state.FoundAt, nodes: state.Nodes, proven: state.Finished);
            Update(snapshot => snapshot with
            {
                Branch = solution,
                LowerBound = state.LowerBound,
                BranchDetails = state.Details
            });
        }
    }

    private void RunDynamicProgramming()
    {
        var (order, dp) = VectorDynamic.Run(DynamicAdapter.From(data), cancellationToken,
            progress == null ? null : status => Update(snapshot => snapshot with { Dp = status }));
        var solution = order == null ? null :
            KemenyDistance.Evaluate(data.Ranks, order, dp.Elapsed, dp.Elapsed, proven: true);
        Update(snapshot => snapshot with { Dp = dp, Dynamic = solution });
    }

    private void RunExperimental()
    {
        var input = ExperimentalAdapter.From(data, estimates.Local);
        var (solution, details) = ExperimentalSearch.Run(input, cancellationToken);
        Update(snapshot => snapshot with { Experimental = solution, ExperimentalDetails = details });
    }

    private void Update(Func<Comparison, Comparison> apply)
    {
        lock (gate)
        {
            current = apply(current);
            current.Proof.VerifyAgreement();
            if (current.PermutationsChecked > 0) progress?.Report(current);
        }
    }
}
