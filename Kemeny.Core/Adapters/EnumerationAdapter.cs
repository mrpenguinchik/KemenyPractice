using System.Numerics;

namespace Kemeny.Core;

internal sealed record EnumerationAdapter(int[,] Votes, TimeSpan PairTime)
{
    internal static EnumerationAdapter From(PreparedRankings data) => new(data.Votes, data.PairTime);

    internal int[] InitialOrder => Enumerable.Range(0, Votes.GetLength(0)).ToArray();
    internal bool UseSmallMask => Votes.GetLength(0) < 64;

    internal BigInteger PermutationCount
    {
        get
        {
            BigInteger count = BigInteger.One;
            for (int i = 2; i <= Votes.GetLength(0); i++) count *= i;
            return count;
        }
    }
}
