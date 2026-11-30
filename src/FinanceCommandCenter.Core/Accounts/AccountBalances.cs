using FinanceCommandCenter.Core.History;

namespace FinanceCommandCenter.Core.Accounts;

public enum BalanceReliability { NoTransactions, Reliable, Uncertain }

/// <summary>
/// A gap in the running balance between two days (FORMULAS.md §F3): no transaction on <see cref="Date"/>
/// starts from the balance the previous day ended with. Difference = first balance before − previous balance after.
/// </summary>
public sealed record BalanceBreak(DateOnly PreviousDate, DateOnly Date, decimal PreviousBalanceAfter, decimal BalanceBefore)
{
    public decimal Difference => BalanceBefore - PreviousBalanceAfter;
}

/// <summary>Balance facts for one account (SPEC §15). Amount left values of different rows are never added together.</summary>
public sealed record AccountBalanceReport(
    AccountProfile Account,
    int Transactions,
    DateOnly? From,
    DateOnly? To,
    decimal? LatestBalance,
    BalanceReliability Reliability,
    string Explanation,
    IReadOnlyList<BalanceBreak> Breaks,
    IReadOnlyList<StoredBankRow> ArithmeticFailures,
    IReadOnlyList<DateOnly> DaysWithUnknownOrder);

/// <summary>Sum of the latest balances of a group's accounts, per currency (FORMULAS.md §F5).</summary>
public sealed record GroupTotal(string Group, string Currency, decimal Total, int Accounts, bool AllReliable);

/// <summary>Running-balance checks and latest reliable balance per account. Formulas: FORMULAS.md §F.</summary>
public static class AccountBalances
{
    public static AccountBalanceReport Calculate(AccountProfile account, IEnumerable<StoredBankRow> allRows)
    {
        var rows = allRows.Where(r => r.AccountProfile == account.Key && r.Currency == account.Currency).ToList();
        if (rows.Count == 0)
            return new(account, 0, null, null, null, BalanceReliability.NoTransactions, "No transactions yet.", [], [], []);

        var arithmetic = rows.Where(r => r.InitialAmount + r.Cost - r.AmountLeft != 0m).OrderBy(r => r.TransactionDate).ThenBy(r => r.Id).ToList();
        var days = rows.GroupBy(r => r.TransactionDate).OrderBy(g => g.Key).Select(g => g.ToList()).ToList();

        var breaks = new List<BalanceBreak>();
        var unknownOrder = new List<DateOnly>();
        for (var i = 0; i < days.Count; i++)
        {
            if (!Single(Ends(days[i]), r => r.AmountLeft) || !Single(Starts(days[i]), r => r.InitialAmount)) unknownOrder.Add(days[i][0].TransactionDate);
            if (i == 0) continue;
            // §F3: a break only when NO row of this day starts from ANY possible end balance of the previous day.
            var previousEnds = Ends(days[i - 1]);
            var starts = days[i].Select(r => r.InitialAmount).ToHashSet();
            if (!previousEnds.Any(e => starts.Contains(e.AmountLeft)))
            {
                var prev = previousEnds.Count > 0 ? previousEnds : days[i - 1];
                var next = Starts(days[i]) is { Count: > 0 } s ? s : days[i];
                breaks.Add(new BalanceBreak(days[i - 1][0].TransactionDate, days[i][0].TransactionDate,
                    Last(prev).AmountLeft, next.OrderBy(r => r.ValueDate).ThenBy(r => r.Id).First().InitialAmount));
            }
        }

        // §F4: the latest balance is the Amount left of the single row that ends the newest day.
        var lastDay = days[^1];
        var ends = Ends(lastDay);
        var date = lastDay[0].TransactionDate;
        decimal latest;
        BalanceReliability reliability;
        string explanation;
        if (Single(ends, r => r.AmountLeft) && ends.All(e => e.InitialAmount + e.Cost - e.AmountLeft == 0m))
        {
            latest = ends[0].AmountLeft;
            reliability = BalanceReliability.Reliable;
            explanation = lastDay.Count == 1
                ? $"Balance after the last transaction on {Formatting.DutchFormat.Date(date)}."
                : $"Balance after the last of {lastDay.Count} transactions on {Formatting.DutchFormat.Date(date)} (order found from the balances).";
        }
        else if (Single(ends, r => r.AmountLeft))
        {
            latest = ends[0].AmountLeft;
            reliability = BalanceReliability.Uncertain;
            explanation = $"The last transaction on {Formatting.DutchFormat.Date(date)} does not add up (balance before + movement ≠ balance after), so this balance may be wrong.";
        }
        else
        {
            latest = Last(ends.Count > 0 ? ends : lastDay).AmountLeft;
            reliability = BalanceReliability.Uncertain;
            explanation = $"There are {lastDay.Count} transactions on {Formatting.DutchFormat.Date(date)} and their order cannot be worked out from the balances. " +
                          "The balance shown is from the one with the latest value date (then the most recently imported), so it may not be the final balance of that day.";
        }

        return new(account, rows.Count, days[0][0].TransactionDate, date, latest, reliability, explanation, breaks, arithmetic, unknownOrder);
    }

    /// <summary>§F5: per group and currency, sum each account's latest balance. Never mixes currencies.</summary>
    public static IReadOnlyList<GroupTotal> GroupTotals(IEnumerable<AccountBalanceReport> reports) =>
        reports.Where(r => r.LatestBalance is not null)
            .GroupBy(r => (Group: r.Account.Group.Length == 0 ? "Ungrouped" : r.Account.Group, r.Account.Currency))
            .OrderBy(g => g.Key.Group, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Key.Currency)
            .Select(g => new GroupTotal(g.Key.Group, g.Key.Currency, g.Sum(r => r.LatestBalance!.Value), g.Count(),
                g.All(r => r.Reliability == BalanceReliability.Reliable)))
            .ToList();

    /// <summary>Rows of one day whose balance after is not the balance before of another row that day (§F2).</summary>
    private static List<StoredBankRow> Ends(List<StoredBankRow> day) =>
        day.Where(a => !day.Any(b => !ReferenceEquals(a, b) && b.InitialAmount == a.AmountLeft && !IsLoopPair(a, b, day))).ToList();

    /// <summary>Rows of one day whose balance before is not the balance after of another row that day.</summary>
    private static List<StoredBankRow> Starts(List<StoredBankRow> day) =>
        day.Where(b => !day.Any(a => !ReferenceEquals(a, b) && a.AmountLeft == b.InitialAmount && !IsLoopPair(a, b, day))).ToList();

    // Two zero-movement rows with the same balance link to each other both ways; ignore that loop.
    private static bool IsLoopPair(StoredBankRow a, StoredBankRow b, List<StoredBankRow> day) =>
        a.Cost == 0m && b.Cost == 0m && a.AmountLeft == b.AmountLeft;

    /// <summary>At least one row, and all of them give the same value (so the order between them does not matter).</summary>
    private static bool Single(List<StoredBankRow> rows, Func<StoredBankRow, decimal> value) =>
        rows.Count > 0 && rows.Select(value).Distinct().Count() == 1;

    private static StoredBankRow Last(List<StoredBankRow> rows) => rows.OrderBy(r => r.ValueDate).ThenBy(r => r.Id).Last();
}
