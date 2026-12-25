using System.Diagnostics;
using System.Numerics;
using Kemeny.Core;

int[,] example = { { 1, 2, 3, 4 }, { 2, 1, 4, 3 }, { 1, 3, 2, 4 } };
var sample = CheckProfile(example);
Check(sample.Exact.Total == 3 && sample.Exact.Distances.SequenceEqual([0, 2, 1]), "Example median");
Check(sample.MeanRanks.SequenceEqual([4.0 / 3, 2, 3, 11.0 / 3]), "Mean ranks");
Check(sample.ExpertDistances.Cast<int>().SequenceEqual([0, 2, 1, 2, 0, 3, 1, 3, 0]), "Expert distances");

var tie = CheckProfile(new int[,] { { 3, 2, 1 }, { 1, 2, 3 } });
Check(tie.Borda.Order.SequenceEqual([0, 1, 2]) && tie.Swaps == 0, "Stable ties, no neutral swaps");
// Equal ranks abstain on their pair, even when the first expert needs a strict start.
var indifferent = CheckProfile(new int[,] { { 1, 1, 1 }, { 1, 1, 1 } }, allowTies: true);
Check(indifferent.Minimum == 0 && indifferent.MeanRanks.SequenceEqual([2d, 2d, 2d]) &&
      indifferent.Votes.Cast<int>().All(v => v == 0) && indifferent.PermutationsChecked == 6, "All tied");
var neutral = CheckProfile(new int[,] { { 1, 1 }, { 2, 1 }, { 1, 1 } }, allowTies: true);
Check(neutral.Votes[0, 1] == 0 && neutral.Votes[1, 0] == 1 && neutral.Minimum == 0 &&
      neutral.Exact.Order.SequenceEqual([1, 0]) && neutral.ExpertDistances.Cast<int>().All(d => d == 0) &&
      neutral.BranchDetails!.InitialCost == 1, "Zero vote and stable first expert");
var split = CheckProfile(new int[,] { { 1, 1, 2 }, { 1, 1, 3 } }, allowTies: true);
Check(split.MeanRanks.SequenceEqual([1.5, 1.5, 3.0]), "Dense and skipped ranks share positions");
var mixed = CheckProfile(new int[,] { { 1, 1, 3 }, { 3, 2, 1 }, { 1, 2, 3 } }, allowTies: true);
Check(mixed.ExpertDistances[0, 1] == 2 && mixed.ExpertDistances[1, 0] == 2 &&
      mixed.ExpertDistances[1, 2] == 3 && mixed.ExpertDistances[0, 2] == 0, "Strict conflicts only");
for (int seed = 0; seed < 24; seed++)
{
    int[,] profile = Rankings.GenerateWithTies(7, 6, seed);
    Check(profile.Cast<int>().SequenceEqual(Rankings.GenerateWithTies(7, 6, seed).Cast<int>()), "Repeatable ties");
    var run = CheckProfile(profile, allowTies: true);
    Check(run.Minimum == BruteMinimum(profile), "Weak experts, strict optimum");
    var refined = Rankings.Refine(profile, run.Local, run.Votes, Accuracy.Exact, untilProof: true);
    Check(refined.Solution.Proven && refined.Solution.Total == run.Minimum, "Refine tied profile");
}

var cycle = CheckProfile(new int[,] { { 1, 2, 3 }, { 3, 1, 2 }, { 2, 3, 1 } });
Check(cycle.Exact.Total == 4 && cycle.Swaps == 0, "Majority cycle");
Check(cycle.BranchDetails is { PairMinimum: 3, CyclePenalty: 1, ImprovementCount: 0, Cut: null },
    "Initial lower bound proves optimum");
Check(tie.BranchDetails?.ImprovementCount == 0, "Tie-breaking does not improve the cost");
Check(tie.Exact.Order.SequenceEqual([0, 1, 2]) && cycle.Exact.Order.SequenceEqual([0, 1, 2]), "Canonical ties");
Check(tie.Reinserted.Proven && tie.Reinsertion.Attempts == 0, "Ties certified without a restart");
Check(cycle.Reinserted.Proven && cycle.Reinsertion is { Attempts: 0, PairMinimum: 3, CyclePenalty: 1 },
    "Triangle certificate before reinsertion");
// The diagonals tie, so only a four-cycle can account for the extra two disagreements.
var square = CheckProfile(new int[,]
{
    { 1, 2, 3, 4 }, { 4, 1, 2, 3 }, { 3, 4, 1, 2 }, { 2, 3, 4, 1 }
});
Check(square.Reinserted is { Total: 10, Proven: true } &&
      square.Reinsertion is { Attempts: 0, PairMinimum: 8, CyclePenalty: 2 }, "Four-cycle certificate");
var rotated = CheckProfile(new int[,] { { 1, 2, 3 }, { 3, 1, 2 } });
Check(rotated.Reinserted.Proven && rotated.Reinserted.Order.SequenceEqual([1, 0, 2]) &&
      rotated.Exact.Order.SequenceEqual([0, 1, 2]), "A certified optimum need not be canonical");

int[,] trap =
{
    { 3, 1, 5, 2, 4 }, { 1, 2, 3, 5, 4 }, { 5, 1, 4, 2, 3 }, { 1, 2, 3, 4, 5 },
    { 2, 4, 3, 5, 1 }, { 4, 5, 1, 2, 3 }, { 4, 3, 5, 1, 2 }
};
var result = CheckProfile(trap);
Check(result.Borda.Total == 30 && result.Borda.Order.SequenceEqual([1, 0, 3, 4, 2]), "Trap Borda");
Check(result.Vector.NeighborTotal == 29 && result.Vector.NeighborOrder.SequenceEqual([0, 1, 3, 4, 2]) &&
      result.Swaps == 1, "Neighbor-only local minimum");
Check(result.Local.Total == 28 && result.Local.Order.SequenceEqual(result.Exact.Order), "Move A past B, D, E");
var stuck = CheckProfile(Rankings.Generate(11, 8, 26));
Check(stuck.Local.Total == 122 && stuck.Exact.Total == 121, "Block optimum can remain suboptimal");
Check(stuck.Reinserted is { Total: 121, Proven: true }, "Reinsertion escapes the block optimum");
var beforeExact = stuck with
{
    Exact = stuck.Exact with { Proven = false }, Branch = stuck.Branch with { Proven = false },
    Dynamic = null, LowerBound = 0, Experimental = null, ExperimentalDetails = null
};
Check(beforeExact.ExactReference == null && beforeExact.Minimum == 121, "Standalone proof before exact methods");
var repeat = Rankings.Compare(Rankings.Generate(11, 8, 26));
Check(repeat.Reinserted.Order.SequenceEqual(stuck.Reinserted.Order) && repeat.Reinsertion == stuck.Reinsertion,
    "Reproducible reinsertion order and search statistics");
Check(repeat.Experimental is { } repeatedExperiment && stuck.Experimental is { } experiment &&
      repeatedExperiment.Order.SequenceEqual(experiment.Order) &&
      repeat.ExperimentalDetails == stuck.ExperimentalDetails,
    "Reproducible experimental order and statistics");
Check(Accuracy.Exact.Accepts(10001, 10001) && !Accuracy.Exact.Accepts(10002, 10001), "Exact threshold");
foreach (var (accuracy, gap) in new[]
{
    (Accuracy.HundredthPercent, 1), (Accuracy.TenthPercent, 10), (Accuracy.OnePercent, 100)
})
{
    Check(accuracy.Accepts(0, 0) && !accuracy.Accepts(1, 0), "Zero lower bound");
    Check(accuracy.Accepts(10000 + gap, 10000) && !accuracy.Accepts(9999 + gap, 9999),
        $"Inclusive threshold relative to lower bound: {accuracy}");
    Check(!accuracy.Accepts(265200, 1), "No 32-bit overflow in gap");
}

// Opposite expert pairs add 28 to every score without changing any preference margin.
var padded = new int[199, 8];
Array.Copy(Rankings.Generate(11, 8, 26), padded, 11 * 8);
for (int e = 11; e < 199; e++)
    for (int i = 0; i < 8; i++) padded[e, i] = e % 2 == 1 ? i + 1 : 8 - i;
var approximate = Rankings.Compare(padded, accuracy: Accuracy.OnePercent);
CheckReinsertion(approximate);
Check(approximate.Reinsertion is { Accuracy: Accuracy.OnePercent, Attempts: 0 } &&
      !approximate.Reinserted.Proven && approximate.Reinserted.Total == 122 + 94 * 28 &&
      approximate.Minimum == 121 + 94 * 28 && approximate.Exact.Proven &&
      approximate.Dynamic?.Total == approximate.Minimum && approximate.Branch.Proven,
    "Approximate early exit leaves independent exact methods running");
var pending = approximate with
{
    Exact = approximate.Borda, Branch = approximate.Local,
    Dynamic = null, LowerBound = 0, Experimental = null, ExperimentalDetails = null
};
Check(pending.Minimum == null && pending.BestLowerBound == approximate.Reinsertion.LowerBound,
    "Tolerance alone cannot establish the minimum");
var combined = pending with { Exact = approximate.Exact with { Proven = false } };
Check(combined.Minimum == approximate.Minimum && combined.ExactReference == null,
    "A feasible order reaching a separate lower bound proves its cost");

var late = CheckProfile(Rankings.Generate(11, 21, 2334));
Check(late.Local.Total == 928 && late.Reinserted is { Total: 927, Proven: true } &&
      late.Dynamic!.Total == 927 && late.Reinsertion is { BestAttempt: > 64, ProofPasses: > 0 } &&
      late.Reinsertion.PairMinimum + late.Reinsertion.CyclePenalty < late.Reinsertion.LowerBound,
    "Triangle proof certifies the late improvement independently of DP");

foreach (var (n, seed, optimum) in new[] { (12, 39, 292), (16, 63, 517), (21, 3, 915), (21, 52, 965) })
{
    var r = CheckProfile(Rankings.Generate(11, n, seed));
    var info = r.Reinsertion;
    int previousBound = Math.Max(info.PairMinimum + info.CyclePenalty, info.TriangleBound);
    Check(previousBound == optimum - 1 && r.Dynamic!.Total == optimum && r.Reinserted.Total == optimum &&
          r.Reinserted.Proven && info.PairProof is { } pair && pair.Forward == optimum && pair.Reverse == optimum,
          $"Two independent pair bounds close the gap n={n}, seed={seed}");
    if (args.Contains("--study"))
        Console.WriteLine($"Pair proof n={n}, seed={seed}, bound {previousBound} -> {info.LowerBound}, " +
            $"passes {info.PairPasses}, {info.PairProof}");
}

var wide = Rankings.Generate(100, 50, 651150144);
var certified = FirstSnapshot(wide, Accuracy.Exact);
Check(certified.Reinserted is { Total: 57018, Proven: true } &&
      certified.Reinsertion is { LowerBound: 57018, ProofPasses: > 0, PairPasses: 0, PairProof: null } &&
      certified.Minimum == 57018 && certified.BestLowerBound == 57018,
    "Independent proof on 50 objects");
var tolerant = FirstSnapshot(wide, Accuracy.OnePercent);
Check(tolerant.Reinsertion.Accuracy == Accuracy.OnePercent &&
      (tolerant.Reinsertion.Attempts < certified.Reinsertion.Attempts ||
       tolerant.Reinsertion.ProofPasses < certified.Reinsertion.ProofPasses) &&
      tolerant.Reinsertion.LowerBound <= 57018 && tolerant.Reinserted.Total >= 57018 &&
      Accuracy.OnePercent.Accepts(tolerant.Reinserted.Total, tolerant.Reinsertion.LowerBound),
    "Tolerance shortens the 50-object search with a certified gap");
var layeredRanks = Rankings.Generate(100, 50, 19);
var layered = FirstSnapshot(layeredRanks, Accuracy.Exact);
Check(layered.Reinsertion is { RankProof: { Minimum: 57343, States: > 0, Layers: < 49 },
      TriangleBound: < 57343, BeforeRetry: null } && layered.Reinserted is { Total: 57343, Proven: true },
    "An empty layer rules out all cheaper orders");
// A unanimous prefix leaves the optimum unchanged and shifts the contested objects to bits 50..99.
var paddedLayers = new int[100, 100];
for (int e = 0; e < 100; e++)
    for (int i = 0; i < 50; i++)
    {
        paddedLayers[e, i] = i + 1;
        paddedLayers[e, i + 50] = layeredRanks[e, i] + 50;
    }
var paddedResult = FirstSnapshot(paddedLayers, Accuracy.Exact);
Check(paddedResult.Reinsertion.RankProof is { Minimum: 57343, States: > 0 } &&
      paddedResult.Reinserted is { Total: 57343, Proven: true } &&
      paddedResult.Reinserted.Order.Take(50).SequenceEqual(Enumerable.Range(0, 50)),
    "Layer proof across both halves of a 100-object mask");
foreach (var (seed, first, minimum) in new[] { (31, 57162, 57160), (90, 57741, 57739), (885, 57297, 57293) })
{
    var r = FirstSnapshot(Rankings.Generate(100, 50, seed), Accuracy.Exact);
    var info = r.Reinsertion;
    Check(info.BeforeRetry == first && info.RankProof is { Layers: 49 } &&
          info.RankProof.Minimum == minimum && info.BestAttempt > 128 && info.Attempts == info.BestAttempt &&
          r.Reinserted.Proven && r.Reinserted.Total == minimum && r.Minimum == minimum,
        $"Best final slack gives the target for further insertions, seed {seed}");
}
// Each of the 18 extra objects ties every other object. Too many equivalent
// prefixes for a complete layer check, but the original 12-object optimum is known.
var baseRanks = Rankings.Generate(11, 12, 39);
var tiedBlock = new int[22, 30];
for (int e = 0; e < 11; e++)
{
    for (int i = 0; i < 12; i++)
    {
        tiedBlock[e, i] = baseRanks[e, i];
        tiedBlock[e + 11, i] = baseRanks[e, i] + 18;
    }
    for (int i = 12; i < 30; i++)
    {
        tiedBlock[e, i] = i + 1;
        tiedBlock[e + 11, i] = 30 - i;
    }
}
var limited = FirstSnapshot(tiedBlock, Accuracy.Exact);
const int blockCost = 2 * 292 + 11 * (30 * 29 / 2 - 12 * 11 / 2);
Check(limited.Reinsertion is { RankProof.LimitReached: true, PairPasses: > 0 } &&
      limited.Reinsertion.LowerBound <= blockCost && limited.Reinserted.Total >= blockCost &&
      limited.Reinserted.Proven == (limited.Reinsertion.LowerBound == limited.Reinserted.Total),
    "Exhausting the layer budget leaves certification to the independent bounds");
Check(result.Exact.Total == 28 && result.Exact.Order.SequenceEqual([1, 3, 4, 0, 2]), "Trap optimum");
var trace = result.BranchDetails!;
Check(trace.InitialCost == 29 && trace.PairMinimum == 26 && trace.FirstImprovements.SequenceEqual([28]),
    "First expert and improving steps");
Console.WriteLine($"Trap: {trace.PairMinimum} + {trace.CyclePenalty}; proof nodes: {trace.ProofNodes}");
bool verifiedCut = false;

var single = CheckProfile(new int[,] { { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 } });
Check(single.Exact.Total == 0 && single.PermutationsChecked == 3_628_800, "Continue after optimal first permutation");
var unanimous = new int[2, 9];
for (int i = 0; i < 9; i++) unanimous[0, i] = unanimous[1, i] = 9 - i;
Check(CheckProfile(unanimous).Exact.Total == 0, "Last permutation in exhaustive search");
CheckProfile(Rankings.Generate(6, 8, 54));

for (int n = 2; n <= 7; n++)
    for (int seed = 0; seed < 4; seed++)
    {
        var ranks = Rankings.Generate(seed + 1, n, seed);
        Check(ranks.GetLength(0) == seed + 1 && ranks.GetLength(1) == n, "Generation dimensions");
        Check(ranks.Cast<int>().SequenceEqual(Rankings.Generate(seed + 1, n, seed).Cast<int>()), "Seed");
        var comparison = CheckProfile(ranks);
        Check(comparison.Exact.Total == BruteMinimum(ranks), $"Oracle n={n}, seed={seed}");
        if (comparison.BranchDetails!.Cut is { } cut)
        {
            Check(BruteMinimum(ranks, cut.Prefix) >= cut.Bound && cut.Bound >= cut.BestAtCut,
                "No completion of this prefix can improve the incumbent");
            verifiedCut = true;
        }
    }
Check(verifiedCut, "Missing example of a rejected prefix");

// Seven-object block with independently verified optimum and 45 unanimous suffix objects.
var block = Rankings.Generate(7, 7, 42);
var full = new int[7, 52];
for (int e = 0; e < 7; e++)
    for (int i = 0; i < 52; i++)
        full[e, i] = i < 7 ? block[e, i] : i + 1;
Check(CheckProfile(full).Branch.Total == BruteMinimum(block), "Full-width branch search");
// Objects 0, 2, 4 form a cycle. The other 49 tie with this cycle and with each other.
// A canonical merge must interleave them instead of concatenating whole components.
var weak = new int[6, 52];
int[] triangle = [0, 2, 4];
var rest = Enumerable.Range(0, 52).Except(triangle).ToArray();
for (int e = 0; e < 6; e++)
{
    var rotation = triangle.Skip(e % 3).Concat(triangle.Take(e % 3));
    var order = (e < 3 ? rotation.Concat(rest) : rest.AsEnumerable().Reverse().Concat(rotation)).ToArray();
    for (int i = 0; i < 52; i++) weak[e, order[i]] = i + 1;
}
var merged = CheckProfile(weak);
Check(merged.Dp is { LargestGroup: 3 } && merged.Dp.Total == 56 &&
      merged.Dynamic!.Order.SequenceEqual(Enumerable.Range(0, 52)), "Interleaved weak components");

// Three cyclic rotations of blocks of sizes 1, n-2, 1. The first expert breaks
// just one majority edge, so the triangle bound proves optimality immediately.
foreach (int n in new[] { 26, 63, 64, 65, 100 })
{
    var largeCycle = new int[3, n];
    for (int i = 0; i < n; i++)
    {
        largeCycle[0, i] = i + 1;
        largeCycle[1, i] = i == 0 ? n : i;
        largeCycle[2, i] = i == n - 1 ? 1 : i + 2;
    }
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var unsupported = Rankings.Compare(largeCycle, timeout.Token, stopEnumeration: new CancellationToken(true));
    Check(unsupported.Dynamic is null && unsupported.Dp is { Groups: 1, Processed: 0, Unavailable.Length: > 0 } dp &&
          dp.LargestGroup == n && dp.Total == (BigInteger.One << n) - 1 &&
          unsupported.Branch.Proven && unsupported.Minimum == 2 * (n - 1) &&
          unsupported.Branch.Order.SequenceEqual(Enumerable.Range(0, n)),
          $"Oversized strongly connected component of size {n}");
}
var demo = Rankings.Generate(11, 21, 22);
var multiple = CheckProfile(demo);
Check(multiple.Branch.Total == 927, "Multiple optimal orders");
Check(multiple.Vector.NeighborTotal == 932 && multiple.Vector.UsedDirectPath &&
      multiple.Local.Total == 927, "Direct transfer path beats neighbor path");
VerifyWithSubsets(demo, multiple);
var maximum = new int[200, 52];
for (int e = 0; e < 200; e++)
    for (int i = 0; i < 52; i++) maximum[e, i] = 52 - i;
var upper = CheckProfile(maximum);
Check(upper.Branch.Total == 0 && upper.Exact.Total > 0, "Independent partial and proven results");
Check(upper.PermutationCount == BigInteger.Parse("80658175170943878571660636856403766975289505440883277824000000000000"), "52!");
for (int i = 0; i < 52; i++) maximum[0, i] = i + 1;
Check(CheckProfile(maximum).Branch.Total == 1326, "Reversed minority at upper limits");
foreach (int n in new[] { 63, 64, 65, 100 })
{
    var descending = new int[200, n];
    for (int e = 0; e < 200; e++)
        for (int i = 0; i < n; i++) descending[e, i] = e == 0 ? i + 1 : n - i;
    var reversed = CheckProfile(descending);
    Check(reversed.Dp is { LargestGroup: 1 } && reversed.Dp.Total == n &&
          reversed.Branch.Total == n * (n - 1) / 2 &&
          reversed.Branch.Order.SequenceEqual(Enumerable.Range(0, n).Reverse()),
          $"High-index predecessors and canonical order on {n} objects");
}
using (var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
{
    var monitor = new MonitorProgress(stop);
    var partial = Rankings.Compare(full, progress: monitor, stopEnumeration: stop.Token);
    Check(monitor.Reported && partial.EnumerationStopped && !partial.Exact.Proven &&
          partial.PermutationsChecked > 1 && partial.Branch.Proven && partial.Dynamic is { Proven: true },
          "Stop only enumeration via progress");
}
using (var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
{
    var monitor = new MonitorProgress(stop);
    Throws<OperationCanceledException>(() => Rankings.Compare(full, stop.Token, monitor, stop.Token));
    Check(monitor.Reported, "Live results before cancellation");
}
Throws<ArgumentException>(() => Rankings.Generate(0, 3, 1));
Throws<ArgumentException>(() => Rankings.Generate(201, 3, 1));
Throws<ArgumentException>(() => Rankings.Generate(2, 1, 1));
Throws<ArgumentException>(() => Rankings.Generate(2, 101, 1));
Throws<ArgumentException>(() => Rankings.Compare(new int[0, 2]));
Throws<ArgumentException>(() => Rankings.Compare(new int[,] { { 1, 2 }, { 2, 2 } }));
Throws<ArgumentException>(() => Rankings.Compare(new int[,] { { 0, 1 } }));
Throws<ArgumentException>(() => Rankings.Compare(new int[,] { { 1, 3 } }));
Throws<OperationCanceledException>(() => Rankings.Compare(example, new CancellationToken(true)));

var timings = TimingStudy.Measure(11, 8, 26, 10_000, Accuracy.Exact);
Solution[] expectedSolutions = [stuck.Exact, stuck.Borda, stuck.Local, stuck.Branch, stuck.Dynamic!, stuck.Reinserted,
    stuck.Experimental!];
Check(timings.Length == expectedSolutions.Length, "One timing per method");
for (int i = 0; i < timings.Length; i++)
{
    var measurement = timings[i];
    var expected = expectedSolutions[i];
    Check(measurement.Status == TimingStatus.Completed && measurement.Total == expected.Total &&
          measurement.Proven == expected.Proven, $"Timing method {i} agrees with Compare");
    Check(measurement.FoundAt >= TimeSpan.Zero && measurement.FoundAt <= measurement.Elapsed,
        $"Timing method {i} finds its result before completion");
}
Check(!timings[1].Proven && !timings[2].Proven && !timings[6].Proven,
    "Completed heuristics do not prove optimality");
Throws<OperationCanceledException>(() => TimingStudy.Measure(11, 8, 26, 10_000, Accuracy.Exact, new CancellationToken(true)));
var shortRun = TimingStudy.Measure(100, 100, 35, 100, Accuracy.Exact);
Check(shortRun.Length == 7, "One timing per method on a short run");
Check(shortRun[0] is { Status: TimingStatus.TimedOut, Proven: false }, "Enumeration times out without proof");
Check(shortRun[4] is { Status: TimingStatus.Unavailable, Total: null, FoundAt: null, Elapsed: null,
    Proven: false, Reason.Length: > 0 }, "Unsupported DP has an explanation and no measurements");

if (args.Contains("--study"))
{
    PrintSample("n=8, seed=26", stuck);
    PrintSample("n=21, seed=22", multiple);
    PrintSample("n=21, seed=2334", late);
    CompareSearches();
}
if (args.Contains("--study50")) StudyLargeProfiles();
if (args.Contains("--study100"))
{
    StudyWidth(50);
    StudyWidth(100);
}
if (args.Contains("--proof100")) CheckExtendedProof();
Console.WriteLine("Kemeny regression checks passed.");

static void CheckExtendedProof()
{
    // Seed 35 crosses the batch boundary. Seed 97 needs a cheaper witness.
    foreach (var (seed, minimum) in new[] { (87, 228633), (35, 231153), (97, 229451) })
    {
        var ranks = Rankings.Generate(100, 100, seed);
        var quick = FirstSnapshot(ranks, Accuracy.Exact);
        if (seed != 97)
            Check(quick.Reinsertion.RankProof?.LimitReached == true && !quick.Reinserted.Proven,
                $"Expected a bounded check at seed {seed}");
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var (s, d) = Rankings.Refine(ranks, quick.Local, quick.Votes, Accuracy.Exact, stop.Token, untilProof: true);
        Check(d.ExtendedProof && s.Proven && d.LowerBound == minimum && s.Total == minimum &&
              s.Distances.Sum() == minimum && s.Order.Order().SequenceEqual(Enumerable.Range(0, 100)),
              $"Unbounded layer check at seed {seed}");
        if (seed == 35) Check(d.RankProof?.PeakWidth >= 65536, "Multiple proof batches");
        Console.WriteLine($"Extended seed {seed}, optimum {minimum}, states {d.RankProof?.States}, " +
            $"total {s.Elapsed.TotalMilliseconds:F2} ms.");
    }
    var input = Rankings.Generate(100, 100, 7);
    var initial = FirstSnapshot(input, Accuracy.Exact);
    using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    var progress = new StopProof(cancel);
    Throws<OperationCanceledException>(() => Rankings.Refine(input, initial.Local, initial.Votes,
        Accuracy.Exact, cancel.Token, untilProof: true, progress: progress));
    Check(progress.SawLayers && initial.Reinserted.Total == 232940 && !initial.Reinserted.Proven,
        "Cancellation during DP leaves the initial solution intact");
    Throws<ArgumentException>(() => Rankings.Refine(input, initial.Local, initial.Votes,
        Accuracy.OnePercent, untilProof: true));
}

static void StudyWidth(int n)
{
    // Collect only sixth-method data. The other searches are cancelled after
    // their first progress report and do not contribute to these timings.
    var elapsed = new double[100];
    var found = new double[100];
    int proven = 0, capped = 0, withinTenth = 0;
    double maxGap = 0;
    Console.WriteLine("objects;seed;total;lower;proven;found_ms;total_ms;states;limit");
    for (int seed = 0; seed < elapsed.Length; seed++)
    {
        var r = FirstSnapshot(Rankings.Generate(100, n, seed), Accuracy.Exact);
        var s = r.Reinserted;
        int lower = r.Reinsertion.LowerBound;
        var rank = r.Reinsertion.RankProof;
        Check(s.Total == s.Distances.Sum() && s.Order.Order().SequenceEqual(Enumerable.Range(0, n)) &&
              lower > 0 && lower <= s.Total && s.Proven == (lower == s.Total) && s.FoundAt <= s.Elapsed,
            $"Invalid estimate on 100x{n}, seed {seed}");
        if (s.Proven) proven++;
        if (rank?.LimitReached == true) capped++;
        if (Accuracy.TenthPercent.Accepts(s.Total, lower)) withinTenth++;
        maxGap = Math.Max(maxGap, 100.0 * (s.Total - lower) / lower);
        elapsed[seed] = s.Elapsed.TotalMilliseconds;
        found[seed] = s.FoundAt.TotalMilliseconds;
        Console.WriteLine($"{n};{seed};{s.Total};{lower};{s.Proven};{found[seed]:F4};{elapsed[seed]:F4};{rank?.States ?? 0};{rank?.LimitReached == true}");
    }
    Array.Sort(elapsed);
    Array.Sort(found);
    Console.WriteLine($"100x{n}: certified {proven}/100, capped {capped}, within 0.1% {withinTenth}, " +
        $"max gap {maxGap:F6}%, median found {(found[49] + found[50]) / 2:F2} ms, " +
        $"median total {(elapsed[49] + elapsed[50]) / 2:F2} ms, p95 {elapsed[94]:F2} ms.");
}

static void StudyLargeProfiles()
{
    // Reference costs from independent optimization of pair orientations subject
    // to transitivity for the 42 previously uncertified profiles.
    var reference = new Dictionary<int, int>
    {
        [1] = 56902, [5] = 56680, [9] = 56989, [12] = 57600, [15] = 55630, [16] = 56416,
        [17] = 57724, [19] = 57343, [20] = 57512, [21] = 56691, [24] = 57082, [26] = 57394,
        [28] = 56984, [29] = 57038, [31] = 57160, [34] = 56817, [37] = 57240, [38] = 57731,
        [40] = 56660, [48] = 56979, [50] = 57074, [52] = 57424, [53] = 56942, [54] = 57808,
        [55] = 57451, [56] = 56228, [61] = 56271, [62] = 56795, [66] = 57390, [68] = 56659,
        [76] = 56933, [77] = 57144, [78] = 57079, [81] = 56868, [82] = 56924, [85] = 56582,
        [86] = 57343, [88] = 56932, [90] = 57739, [92] = 57567, [93] = 56602, [95] = 57539
    };
    var times = new double[100];
    int retries = 0, layers = 0;
    for (int seed = 0; seed < times.Length; seed++)
    {
        var r = FirstSnapshot(Rankings.Generate(100, 50, seed), Accuracy.Exact);
        var s = r.Reinserted;
        Check(s.Proven && r.Reinsertion.LowerBound == s.Total && s.Total == s.Distances.Sum() &&
              s.Order.Order().SequenceEqual(Enumerable.Range(0, 50)), $"Independent proof, seed {seed}");
        if (reference.TryGetValue(seed, out int expected))
            Check(s.Total == expected, $"Independent reference cost, seed {seed}");
        if (r.Reinsertion.RankProof != null) layers++;
        if (r.Reinsertion.BeforeRetry != null) retries++;
        times[seed] = s.Elapsed.TotalMilliseconds;
    }
    Array.Sort(times);
    Console.WriteLine($"100x50: 100/100 certified, {reference.Count} references matched, " +
        $"{layers} layer checks, {retries} retries. Median {(times[49]+times[50])/2:F2} ms, " +
        $"p95 {times[94]:F2} ms, max {times[^1]:F2} ms.");
}

static Comparison FirstSnapshot(int[,] ranks, Accuracy accuracy)
{
    using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    var monitor = new FirstProgress(stop);
    Throws<OperationCanceledException>(() => Rankings.Compare(ranks, stop.Token, monitor, accuracy: accuracy));
    return monitor.First ?? throw new InvalidOperationException($"No progress before timeout: {accuracy}");
}

static void PrintSample(string label, Comparison r)
{
    static string Timing(Solution s) => $"{s.Total} ({s.Elapsed.TotalMilliseconds:F3} ms)";
    Console.WriteLine($"{label}: brute {(r.Exact.Proven ? Timing(r.Exact) : "stopped")}, " +
        $"Borda {Timing(r.Borda)}, transfers {Timing(r.Local)}, reinsertion {Timing(r.Reinserted)} " +
        $"(best attempt {r.Reinsertion.BestAttempt}/{r.Reinsertion.Attempts}, certified {r.Reinserted.Proven}), " +
        $"branch {Timing(r.Branch)}, DP {Timing(r.Dynamic!)}.");
}

static void CompareSearches()
{
    int borda = 0, before = 0, after = 0, count = 0, brute = 0, branch = 0, exhaustive = 0;
    static double Median(IEnumerable<TimeSpan> times)
    {
        var samples = times.Select(t => t.TotalMilliseconds).Order().ToArray();
        return (samples[(samples.Length - 1) / 2] + samples[samples.Length / 2]) / 2;
    }
    var runs = new List<Comparison>();
    foreach (int n in new[] { 8, 12, 16, 21 })
    for (int seed = 0; seed < 100; seed++)
    {
        var r = Rankings.Compare(Rankings.Generate(11, n, seed), stopEnumeration: new CancellationToken(n > 10));
        var dp = r.Dynamic!;
        if (dp.Proven && dp.Total == r.Branch.Total && dp.Order.SequenceEqual(r.Branch.Order)) branch++;
        if (n <= 10)
        {
            exhaustive++;
            if (r.Exact.Proven && dp.Total == r.Exact.Total && dp.Order.SequenceEqual(r.Exact.Order)) brute++;
        }
        Check(r.Branch.Proven && r.Branch.Total <= r.Local.Total && r.Local.Total <= r.Vector.NeighborTotal,
            $"Search regression n={n}, seed={seed}");
        CheckReinsertion(r);
        if (r.Borda.Total == r.Branch.Total) borda++;
        if (r.Vector.NeighborTotal == r.Branch.Total) before++;
        if (r.Local.Total == r.Branch.Total) after++;
        count++;
        runs.Add(r);
    }
    foreach (var group in runs.GroupBy(r => r.Borda.Order.Length))
    {
        string bruteTime = group.All(r => r.Exact.Proven) ? Median(group.Select(r => r.Exact.Elapsed)).ToString("F4") : "stopped";
        Console.WriteLine($"n={group.Key}, optimal Borda {group.Count(r => r.Borda.Total == r.Minimum)}, " +
            $"transfers {group.Count(r => r.Local.Total == r.Minimum)}, " +
            $"reinsertion {group.Count(r => r.Reinserted.Total == r.Minimum)} " +
            $"(certified {group.Count(r => r.Reinserted.Proven)}); median ms: brute {bruteTime}, " +
            $"Borda {Median(group.Select(r => r.Borda.Elapsed)):F4}, transfers {Median(group.Select(r => r.Local.Elapsed)):F4}, " +
            $"reinsertion {Median(group.Select(r => r.Reinserted.Elapsed)):F4}, " +
            $"branch {Median(group.Select(r => r.Branch.Elapsed)):F4}, DP {Median(group.Select(r => r.Dynamic!.Elapsed)):F4}");
    }
    Console.WriteLine($"Same optimum and order: DP vs branch {branch}/{count}, DP vs brute {brute}/{exhaustive}.");
    Console.WriteLine($"Optimal scores in {count} profiles: Borda {borda}, neighbors {before}, with transfers {after}, " +
        $"reinsertion {runs.Count(r => r.Reinserted.Total == r.Minimum)} (certified {runs.Count(r => r.Reinserted.Proven)}).");
    Check(branch == count && brute == exhaustive, "Study exact agreement");
    Check(runs.All(r => r.Reinserted.Proven && r.Reinsertion.LowerBound == r.Branch.Total),
        "Independent proof for all 400 study profiles");
}

static void CheckReinsertion(Comparison comparison)
{
    var solution = comparison.Reinserted;
    var local = comparison.Local;
    var details = comparison.Reinsertion;
    int optimum = comparison.Branch.Total;
    int bound = details.LowerBound;
    Check(optimum <= solution.Total && solution.Total <= local.Total, "Reinsertion quality");
    Check(details.PairMinimum == comparison.BranchDetails!.PairMinimum && details.CyclePenalty >= 0 &&
          details.PairMinimum + details.CyclePenalty <= bound && bound <= optimum &&
          solution.Proven == (bound == solution.Total), "Independent reinsertion bound");
    if (details.PairProof is { } pair)
    {
        int first = Array.IndexOf(solution.Order, pair.First);
        int second = Array.IndexOf(solution.Order, pair.Second);
        Check(first >= 0 && first < second && details.PairPasses > 0 &&
              pair.LowerBound == Math.Min(pair.Forward, pair.Reverse) && pair.LowerBound <= optimum,
              "Valid pair and unconditional lower bound");
        int exactBound = Array.IndexOf(comparison.Branch.Order, pair.First) < Array.IndexOf(comparison.Branch.Order, pair.Second)
            ? pair.Forward : pair.Reverse;
        Check(exactBound <= optimum, "Bound for orientation of the exact order");
    }
    Check(details.Limit == (details.BeforeRetry == null ? 128 : 1024) &&
          details.Attempts >= 0 && details.Attempts <= details.Limit &&
          (details.Accuracy.Accepts(solution.Total, bound) || details.Attempts == details.Limit), "Reinsertion budget");
    Check(details.BestAttempt >= 0 && details.BestAttempt <= details.Attempts &&
          details.NeutralRestarts >= 0 && details.NeutralRestarts <= details.Attempts, "Reinsertion counters");
    Check(solution.Elapsed >= local.Elapsed && solution.FoundAt <= solution.Elapsed, "Cumulative reinsertion time");
    if (solution.Total == local.Total)
        Check(details.BestAttempt == 0 && solution.FoundAt == local.FoundAt && solution.Order.SequenceEqual(local.Order),
            "Equal scores preserve the first answer and hit time");
    else
        Check(details.BestAttempt > 0 && solution.FoundAt >= local.Elapsed, "Improvement after local search");
}

static Comparison CheckProfile(int[,] ranks, bool allowTies = false)
{
    var original = (int[,])ranks.Clone();
    bool stopped = ranks.GetLength(1) > 10;
    var comparison = Rankings.Compare(ranks, stopEnumeration: new CancellationToken(stopped));
    Check(comparison.Reinsertion.Accuracy == Accuracy.Exact, "Default exact accuracy");
    Check(original.Cast<int>().SequenceEqual(ranks.Cast<int>()), "Input unchanged");
    var experts = Enumerable.Range(0, ranks.GetLength(0)).ToArray();
    var objects = Enumerable.Range(0, ranks.GetLength(1)).ToArray();
    if (!allowTies)
        foreach (int e in experts)
            Check(objects.Select(i => ranks[e, i]).Order().SequenceEqual(Enumerable.Range(1, objects.Length)),
                  "Rank permutation");
    foreach (int i in objects)
        foreach (int j in objects)
            Check(comparison.Votes[i, j] == experts.Count(e => ranks[e, i] < ranks[e, j]), "Pair votes");

    void CheckSolution(Solution solution)
    {
        Check(solution.Order.Order().SequenceEqual(objects), "Order permutation");
        var distances = experts.Select(e => Distance(ranks, e, solution.Order)).ToArray();
        Check(solution.Distances.SequenceEqual(distances) && solution.Total == distances.Sum(), "Distances");
    }

    CheckSolution(comparison.Borda);
    CheckSolution(comparison.Local);
    CheckSolution(comparison.Reinserted);
    CheckReinsertion(comparison);
    var expectedMeans = objects.Select(i => experts.Average(e => allowTies
        ? 1 + objects.Count(j => ranks[e, j] < ranks[e, i]) +
          0.5 * objects.Count(j => i != j && ranks[e, j] == ranks[e, i])
        : ranks[e, i])).ToArray();
    Check(comparison.MeanRanks.SequenceEqual(expectedMeans) &&
          comparison.Borda.Order.SequenceEqual(objects.OrderBy(i => expectedMeans[i])), "Borda");
    var exact = comparison.Exact;
    CheckSolution(exact);
    var branch = comparison.Branch;
    CheckSolution(branch);
    var dp = comparison.Dynamic ?? throw new InvalidOperationException("Missing DP solution");
    var states = comparison.Dp ?? throw new InvalidOperationException("Missing DP statistics");
    CheckSolution(dp);
    var experimental = comparison.Experimental ?? throw new InvalidOperationException("Missing experimental solution");
    var experimentDetails = comparison.ExperimentalDetails ??
        throw new InvalidOperationException("Missing experimental details");
    CheckSolution(experimental);
    Check(experimental.Total >= branch.Total && experimental.Total <= comparison.Local.Total &&
          !experimental.Proven && experimentDetails.Attempts >= 0 &&
          experimentDetails.Attempts <= experimentDetails.Limit && experimentDetails.AcceptedWorse >= 0,
        "Experimental order is feasible, not worse than transfers, and not overclaimed");
    Check(dp.Proven && dp.Total == branch.Total && dp.Order.SequenceEqual(branch.Order) &&
          dp.Distances.SequenceEqual(branch.Distances), "Canonical dynamic optimum");
    Check(states.Unavailable is null && states.Processed == states.Total && states.Total > 0, "DP completion");
    if (objects.Length <= 25)
        Check(states.LargestGroup == objects.Length && states.Total == (1L << objects.Length) - 1, "Subset count");
    var trace = comparison.BranchDetails!;
    var firstOrder = objects.OrderBy(i => ranks[0, i]).ToArray();
    Check(trace.InitialCost == experts.Sum(e => Distance(ranks, e, firstOrder)) &&
          (allowTies || trace.InitialCost == experts.Sum(e => comparison.ExpertDistances[0, e])) &&
          trace.PairMinimum + trace.CyclePenalty <= branch.Total && branch.Total <= trace.InitialCost,
          "Branch bounds and starting cost");
    Check(trace.ProofNodes > 0 && trace.ProofNodes < branch.Nodes, "Proof and selection phases");
    int previous = trace.InitialCost;
    foreach (int cost in trace.FirstImprovements)
    {
        Check(cost < previous && cost >= branch.Total, "Strictly better record");
        previous = cost;
    }
    Check(branch.Proven && comparison.Minimum == branch.Total &&
          branch.Total <= Math.Min(comparison.Local.Total, exact.Total), "Proven optimum");
    var count = Enumerable.Range(1, objects.Length).Aggregate(BigInteger.One, (a, b) => a * b);
    Check(comparison.PermutationCount == count && comparison.EnumerationStopped == stopped &&
          exact.Proven == !stopped, "Enumeration status");
    if (stopped)
        Check(comparison.PermutationsChecked > 0 && comparison.PermutationsChecked < count, "Partial count");
    else
    {
        Check(comparison.PermutationsChecked == count, "Exhaustive count");
        Check(branch.Total == exact.Total && branch.Order.SequenceEqual(exact.Order), "Canonical optimum");
    }
    Check(branch.FoundAt <= branch.Elapsed && exact.FoundAt <= exact.Elapsed,
        "Time of first hit");
    var vector = comparison.Vector;
    int gain = comparison.Borda.Total - vector.NeighborTotal;
    Check(comparison.Swaps >= 0 && gain >= comparison.Swaps && (comparison.Swaps == 0) == (gain == 0),
          "Strict improvement");
    for (int i = 1; i < objects.Length; i++)
    {
        var neighbor = (int[])vector.NeighborOrder.Clone();
        (neighbor[i - 1], neighbor[i]) = (neighbor[i], neighbor[i - 1]);
        Check(experts.Sum(e => Distance(ranks, e, neighbor)) >= vector.NeighborTotal, "Neighbor minimum");
    }
    int Score(int[] order) => experts.Sum(e => Distance(ranks, e, order));
    Check(Score(vector.NeighborOrder) == vector.NeighborTotal, "Neighbor score");
    int Replay(int[] start, VectorMove[] moves, bool selected)
    {
        var order = (int[])start.Clone();
        int score = Score(order);
        foreach (var move in moves)
        {
            int index = Array.IndexOf(order, move.Left[0]);
            var pair = move.Left.Concat(move.Right).ToArray();
            Check(order.Skip(index).Take(pair.Length).SequenceEqual(pair), "Move operands");
            move.Right.Concat(move.Left).ToArray().CopyTo(order, index);
            score -= move.Gain;
            Check(move.Gain > 0 && Score(order) == score, "Transfer gain");
        }
        if (selected) Check(order.SequenceEqual(comparison.Local.Order), "Selected order");
        if (objects.Length <= 10)
            for (int a = 0; a < order.Length; a++)
            for (int b = a + 1; b < order.Length; b++)
            for (int c = b + 1; c <= order.Length; c++)
                Check(Score([..order[..a], ..order[b..c], ..order[a..b], ..order[c..]]) >= score,
                    "No further block move");
        return score;
    }
    int viaNeighbors = Replay(vector.NeighborOrder, vector.AfterNeighbors, !vector.UsedDirectPath);
    int direct = comparison.Swaps == 0 ? viaNeighbors :
        Replay(comparison.Borda.Order, vector.FromBorda, vector.UsedDirectPath);
    Check(Math.Min(viaNeighbors, direct) == comparison.Local.Total, "Best path");
    return comparison;
}

// Independent check of branch and bound. Append the LAST object to each
// subset, then recover the smallest feasible first object directly from ranks.
static void VerifyWithSubsets(int[,] ranks, Comparison result)
{
    var watch = Stopwatch.StartNew();
    int n = ranks.GetLength(1);
    var penalty = new int[n, n];
    for (int x = 0; x < n; x++)
    for (int y = 0; y < n; y++)
    for (int e = 0; e < ranks.GetLength(0); e++)
        if (ranks[e, x] < ranks[e, y]) penalty[x, y]++;

    var cost = new int[1 << n];
    for (int set = 1; set < cost.Length; set++)
    {
        cost[set] = int.MaxValue;
        for (int candidates = set; candidates != 0; candidates &= candidates - 1)
        {
            int last = BitOperations.TrailingZeroCount(candidates);
            int prior = set ^ (1 << last);
            int score = cost[prior];
            for (int bits = prior; bits != 0; bits &= bits - 1)
                score += penalty[last, BitOperations.TrailingZeroCount(bits)];
            cost[set] = Math.Min(cost[set], score);
        }
    }
    int remaining = cost.Length - 1;
    Check(cost[remaining] == result.Branch.Total && cost[remaining] == result.Dynamic!.Total, "Independent subset minimum");
    foreach (int actual in result.Dynamic!.Order)
    {
        var possible = Enumerable.Range(0, n).Where(x => (remaining & (1 << x)) != 0).ToArray();
        int first = possible.First(x => cost[remaining ^ (1 << x)] + possible.Sum(y => penalty[y, x]) == cost[remaining]);
        Check(first == actual, "Independent lexicographic minimum");
        remaining ^= 1 << first;
    }
    Console.WriteLine($"Oracle: {cost.Length - 1} subsets, {watch.Elapsed.TotalMilliseconds:F2} ms, total {cost[^1]}.");
    Console.WriteLine(string.Join(" ", result.Branch.Order.Select(i => (char)('A' + i))));
}

static int Distance(int[,] ranks, int expert, int[] order)
{
    int count = 0;
    for (int i = 0; i < order.Length; i++)
        for (int j = i + 1; j < order.Length; j++)
            if (ranks[expert, order[i]] > ranks[expert, order[j]])
                count++;
    return count;
}

static int BruteMinimum(int[,] ranks, int[]? prefix = null)
{
    prefix ??= [];
    var order = prefix.Concat(Enumerable.Range(0, ranks.GetLength(1)).Except(prefix)).ToArray();
    int best = int.MaxValue;
    void Visit(int pos)
    {
        if (pos == order.Length)
        {
            int score = Enumerable.Range(0, ranks.GetLength(0)).Sum(e => Distance(ranks, e, order));
            best = Math.Min(best, score);
            return;
        }
        for (int i = pos; i < order.Length; i++)
        {
            (order[pos], order[i]) = (order[i], order[pos]);
            Visit(pos + 1);
            (order[pos], order[i]) = (order[i], order[pos]);
        }
    }
    Visit(prefix.Length);
    return best;
}

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}");
}

sealed class StopProof(CancellationTokenSource stop) : IProgress<ProofProgress>
{
    public bool SawLayers { get; private set; }
    public void Report(ProofProgress value)
    {
        if (value.States == 0) return;
        SawLayers = true;
        stop.Cancel();
    }
}

sealed class FirstProgress(CancellationTokenSource stop) : IProgress<Comparison>
{
    public Comparison? First { get; private set; }
    public void Report(Comparison value)
    {
        First ??= value;
        stop.Cancel();
    }
}

sealed class MonitorProgress(CancellationTokenSource stop) : IProgress<Comparison>
{
    public bool Reported { get; private set; }
    public void Report(Comparison value)
    {
        if (value.PermutationsChecked <= 1 || stop.IsCancellationRequested) return;
        Reported = true;
        stop.Cancel();
    }
}
