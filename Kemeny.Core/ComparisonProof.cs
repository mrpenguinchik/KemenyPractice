namespace Kemeny.Core;

// Объединяем доказательства всех методов. Достижимая сумма даёт верхнюю
// границу. При её совпадении с нижней известен точный минимум.
internal readonly struct ComparisonProof(Comparison result)
{
    internal Solution? ExactReference => result.Dynamic ??
        (result.Exact.Proven ? result.Exact : result.Branch.Proven ? result.Branch : null);

    internal int LowerBound => Math.Max(
        Math.Max(ExactReference?.Total ?? 0, result.PriorLowerBound),
        Math.Max(result.LowerBound, result.Reinsertion.LowerBound));

    internal int UpperBound
    {
        get
        {
            int best = Math.Min(result.Exact.Total, result.Branch.Total);
            best = Math.Min(best, result.Reinsertion.RankProof?.Minimum ?? result.Reinserted.Total);
            if (result.Dynamic != null) best = Math.Min(best, result.Dynamic.Total);
            if (result.Experimental != null) best = Math.Min(best, result.Experimental.Total);
            return Math.Min(best, result.PriorUpperBound);
        }
    }

    internal int? Minimum => LowerBound == UpperBound ? LowerBound : null;

    internal void VerifyAgreement()
    {
        if (LowerBound > UpperBound || result.Reinsertion.LowerBound > result.Reinserted.Total)
            throw new InvalidOperationException("Нижняя граница превышает сумму найденного порядка.");

        var reference = ExactReference;
        if (reference == null) return;
        // Вставки сохраняют первый минимум. Сравниваем порядки только у
        // точных методов с одинаковым правилом разрешения ничьих.
        Check(result.Exact, "полного перебора");
        Check(result.Branch, "ветвей и границ");

        void Check(Solution other, string name)
        {
            if (!other.Proven || ReferenceEquals(reference, other)) return;
            if (reference.Total != other.Total || !reference.Order.SequenceEqual(other.Order))
                throw new InvalidOperationException($"Результат {name} отличается от другого точного решения.");
        }
    }
}
