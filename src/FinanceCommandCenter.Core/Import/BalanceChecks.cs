namespace FinanceCommandCenter.Core.Import;

public enum BalanceOrder { Unknown, OldestFirst, NewestFirst }

/// <param name="ContinuityBreaks">Pairs of rows where the balance chain does not connect (Level 2).</param>
public sealed record BalanceCheckResult(
    int Level1Passed,
    int Level1Failed,
    BalanceOrder Order,
    int Level2Links,
    IReadOnlyList<(int FromRow, int ToRow, decimal Difference)> ContinuityBreaks,
    string Summary);

/// <summary>
/// Bank balance validation (SPEC §4, D5). Nothing is corrected automatically; every finding is shown.
/// Level 1: Initial amount + Cost = Amount left, per row.
/// Level 2: consecutive rows connect: previous Amount left = next Initial amount, in the order of the sheet.
/// The sheet may list oldest-first or newest-first; the direction with more connections is used.
/// </summary>
public static class BalanceChecks
{
    public static BalanceCheckResult Run(IReadOnlyList<BankRecord> rows, List<ImportIssue> issues)
    {
        int passed = 0, failed = 0;
        foreach (var r in rows)
        {
            if (r.PassesArithmeticCheck) { passed++; continue; }
            failed++;
            issues.Add(new(IssueSeverity.Warning, DatasetKind.Bank, r.RowNumber, "Amount left",
                $"Level 1 check: Initial amount {r.InitialAmount:0.00} + Cost {r.Cost:0.00} = {r.InitialAmount + r.Cost:0.00}, " +
                $"but Amount left is {r.AmountLeft:0.00} (difference {-r.ArithmeticDifference:0.00})."));
        }

        if (rows.Count < 2)
            return new(passed, failed, BalanceOrder.Unknown, 0, [], Summary(passed, failed, BalanceOrder.Unknown, 0, 0, rows.Count));

        int oldestFirstLinks = 0, newestFirstLinks = 0;
        for (var i = 0; i + 1 < rows.Count; i++)
        {
            if (rows[i].AmountLeft == rows[i + 1].InitialAmount) oldestFirstLinks++;
            if (rows[i + 1].AmountLeft == rows[i].InitialAmount) newestFirstLinks++;
        }

        if (oldestFirstLinks == 0 && newestFirstLinks == 0)
        {
            issues.Add(new(IssueSeverity.Warning, DatasetKind.Bank, null, null,
                "Level 2 check: no two consecutive rows connect (Amount left → next Initial amount), so the transaction order cannot be established."));
            return new(passed, failed, BalanceOrder.Unknown, 0, [], Summary(passed, failed, BalanceOrder.Unknown, 0, 0, rows.Count));
        }

        var order = oldestFirstLinks >= newestFirstLinks ? BalanceOrder.OldestFirst : BalanceOrder.NewestFirst;
        var breaks = new List<(int, int, decimal)>();
        for (var i = 0; i + 1 < rows.Count; i++)
        {
            var (earlier, later) = order == BalanceOrder.OldestFirst ? (rows[i], rows[i + 1]) : (rows[i + 1], rows[i]);
            if (earlier.AmountLeft == later.InitialAmount) continue;
            var diff = later.InitialAmount - earlier.AmountLeft;
            breaks.Add((earlier.RowNumber, later.RowNumber, diff));
            issues.Add(new(IssueSeverity.Warning, DatasetKind.Bank, later.RowNumber, "Initial amount",
                $"Level 2 check: row {earlier.RowNumber} ends at {earlier.AmountLeft:0.00} but row {later.RowNumber} starts at {later.InitialAmount:0.00} " +
                $"(difference {diff:0.00}). Possible causes: a missing transaction, wrong amount, different order or a bank adjustment."));
        }

        var links = rows.Count - 1 - breaks.Count;
        return new(passed, failed, order, links, breaks, Summary(passed, failed, order, links, breaks.Count, rows.Count));
    }

    private static string Summary(int passed, int failed, BalanceOrder order, int links, int breaks, int count)
    {
        var level1 = failed == 0 ? $"Level 1: all {passed} rows add up." : $"Level 1: {passed} rows add up, {failed} do not.";
        var level2 = order switch
        {
            BalanceOrder.Unknown when count < 2 => "Level 2: needs at least two rows.",
            BalanceOrder.Unknown => "Level 2: order could not be established.",
            _ => $"Level 2 ({(order == BalanceOrder.OldestFirst ? "oldest first" : "newest first")}): {links} of {count - 1} links connect" +
                 (breaks == 0 ? "." : $", {breaks} break(s)."),
        };
        return level1 + " " + level2;
    }
}
