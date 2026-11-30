namespace FinanceCommandCenter.Core.Import;

/// <summary>
/// Finds identical rows INSIDE one workbook (SPEC §3 step 7). Nothing is removed: identical rows can be
/// legitimate (occurrence-aware matching against history comes in Phase 3).
/// </summary>
public static class DuplicateFinder
{
    public static int FindBank(IReadOnlyList<BankRecord> rows, List<ImportIssue> issues)
    {
        var count = 0;
        foreach (var group in rows.GroupBy(r => (r.TransactionDate, r.ValueDate, r.InitialAmount, r.Cost, r.AmountLeft)).Where(g => g.Count() > 1))
        {
            var list = group.ToList();
            count += list.Count;
            issues.Add(new(IssueSeverity.Warning, DatasetKind.Bank, list[0].RowNumber, null,
                $"Possible duplicate: rows {string.Join(", ", list.Select(r => r.RowNumber))} have the same dates, balances and Cost. " +
                "Because the balances are identical too, please check whether one was entered twice."));
        }
        return count;
    }

    public static int FindCosts(IReadOnlyList<CostRecord> rows, List<ImportIssue> issues)
    {
        var count = 0;
        foreach (var group in rows.GroupBy(r => (r.Date, r.Cost, r.Currency, Description: r.Description.ToLowerInvariant(), r.Name1, r.Name2)).Where(g => g.Count() > 1))
        {
            var list = group.ToList();
            count += list.Count;
            issues.Add(new(IssueSeverity.Warning, DatasetKind.Costs, list[0].RowNumber, null,
                $"Identical purchases on rows {string.Join(", ", list.Select(r => r.RowNumber))}. " +
                "They are all kept (buying the same thing twice can be real). Remove one in Excel if it was a typing mistake."));
        }
        return count;
    }
}
