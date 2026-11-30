using FinanceCommandCenter.Core.Accounts;
using FinanceCommandCenter.Core.History;

namespace FinanceCommandCenter.Tests.Accounts;

/// <summary>FORMULAS.md §F with made-up balances.</summary>
public class AccountBalancesTests
{
    private static readonly AccountProfile Main = AccountRules.DefaultProfile();
    private static long _id;

    private static StoredBankRow Row(string date, decimal before, decimal cost, decimal? after = null, int valueDay = 0, string account = "Main account") =>
        new(++_id, account, "EUR", DateOnly.ParseExact(date, "dd-MM-yyyy"), DateOnly.ParseExact(date, "dd-MM-yyyy").AddDays(valueDay),
            before, cost, after ?? before + cost, null, 1, (int)_id);

    [Fact]
    public void No_rows_means_no_balance()
    {
        var r = AccountBalances.Calculate(Main, []);
        Assert.Equal(BalanceReliability.NoTransactions, r.Reliability);
        Assert.Null(r.LatestBalance);
    }

    [Fact]
    public void Latest_balance_is_the_amount_left_of_the_newest_row_regardless_of_import_order()
    {
        // Imported newest-first: ids do not follow the dates.
        var rows = new[] { Row("05-09-2026", 2200m, -45.10m), Row("02-09-2026", 3000m, -800m), Row("01-09-2026", 1000m, 2000m) };
        var r = AccountBalances.Calculate(Main, rows);
        Assert.Equal(2154.90m, r.LatestBalance);
        Assert.Equal(BalanceReliability.Reliable, r.Reliability);
        Assert.Empty(r.Breaks);
        Assert.Empty(r.DaysWithUnknownOrder);
        Assert.Equal((3, new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 5)), (r.Transactions, r.From!.Value, r.To!.Value));
    }

    [Fact]
    public void Same_day_order_is_found_from_the_balances_chain()
    {
        // Three rows on one day, stored in a scrambled order: 100 → 90 → 70 → 75.
        var rows = new[] { Row("10-10-2026", 70m, 5m), Row("10-10-2026", 100m, -10m), Row("10-10-2026", 90m, -20m) };
        var r = AccountBalances.Calculate(Main, rows);
        Assert.Equal(75m, r.LatestBalance);
        Assert.Equal(BalanceReliability.Reliable, r.Reliability);
        Assert.Contains("order found from the balances", r.Explanation);
    }

    [Fact]
    public void Unknown_same_day_order_is_explained_not_guessed_silently()
    {
        // Two rows on the last day that do not link to each other: which came last cannot be known.
        var rows = new[] { Row("01-10-2026", 100m, -10m), Row("02-10-2026", 90m, -5m, valueDay: 1), Row("02-10-2026", 50m, 10m) };
        var r = AccountBalances.Calculate(Main, rows);
        Assert.Equal(BalanceReliability.Uncertain, r.Reliability);
        Assert.Equal(85m, r.LatestBalance); // latest value date
        Assert.Contains("cannot be worked out", r.Explanation);
        Assert.Contains(new DateOnly(2026, 10, 2), r.DaysWithUnknownOrder);
        Assert.Empty(r.Breaks); // one of the rows starts from the previous day's 90
    }

    [Fact]
    public void A_gap_between_days_is_a_discrepancy_with_its_difference()
    {
        var rows = new[] { Row("01-10-2026", 100m, -10m), Row("03-10-2026", 120m, -20m), Row("04-10-2026", 100m, 1m) };
        var r = AccountBalances.Calculate(Main, rows);
        var b = Assert.Single(r.Breaks);
        Assert.Equal((new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 3), 90m, 120m, 30m),
            (b.PreviousDate, b.Date, b.PreviousBalanceAfter, b.BalanceBefore, b.Difference));
        Assert.Equal(BalanceReliability.Reliable, r.Reliability);
    }

    [Fact]
    public void A_row_that_does_not_add_up_is_listed_and_makes_a_final_balance_uncertain()
    {
        var rows = new[] { Row("01-10-2026", 100m, -10m), Row("02-10-2026", 90m, -10m, after: 81m) };
        var r = AccountBalances.Calculate(Main, rows);
        Assert.Single(r.ArithmeticFailures);
        Assert.Equal(BalanceReliability.Uncertain, r.Reliability);
        Assert.Equal(81m, r.LatestBalance);
        Assert.Contains("does not add up", r.Explanation);
    }

    [Fact]
    public void Zero_movement_rows_with_the_same_balance_do_not_make_the_balance_uncertain()
    {
        var rows = new[] { Row("01-10-2026", 100m, 0m), Row("01-10-2026", 100m, 0m) };
        var r = AccountBalances.Calculate(Main, rows);
        Assert.Equal((100m, BalanceReliability.Reliable), (r.LatestBalance!.Value, r.Reliability));
    }

    [Fact]
    public void Other_accounts_and_currencies_are_ignored()
    {
        var rows = new[] { Row("01-10-2026", 100m, -10m), Row("05-10-2026", 5m, 5m, account: "acct-other") };
        Assert.Equal(90m, AccountBalances.Calculate(Main, rows).LatestBalance);
    }

    [Fact]
    public void Group_totals_add_latest_balances_per_currency_only()
    {
        AccountBalanceReport Rep(string name, string group, string cur, decimal? bal, BalanceReliability rel = BalanceReliability.Reliable) =>
            new(new AccountProfile(1, name, name, cur, AccountType.Current, group, false), 1, null, null, bal, rel, "", [], [], []);
        var totals = AccountBalances.GroupTotals([
            Rep("a", "Family", "EUR", 100.10m), Rep("b", "Family", "EUR", 50m, BalanceReliability.Uncertain),
            Rep("c", "Family", "USD", 7m), Rep("d", "", "EUR", 1m), Rep("e", "Family", "EUR", null),
        ]);
        Assert.Equal(3, totals.Count);
        var eur = Assert.Single(totals, t => t.Group == "Family" && t.Currency == "EUR");
        Assert.Equal((150.10m, 2, false), (eur.Total, eur.Accounts, eur.AllReliable));
        Assert.Contains(totals, t => t.Group == "Family" && t.Currency == "USD" && t.Total == 7m);
        Assert.Contains(totals, t => t.Group == "Ungrouped" && t.Total == 1m);
    }
}
