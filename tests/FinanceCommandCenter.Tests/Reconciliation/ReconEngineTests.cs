using FinanceCommandCenter.Core.Accounts;
using FinanceCommandCenter.Core.Costs;
using FinanceCommandCenter.Core.History;
using FinanceCommandCenter.Core.Reconciliation;

namespace FinanceCommandCenter.Tests.Reconciliation;

/// <summary>Pure reconciliation logic (FORMULAS.md §H) on made-up rows.</summary>
public sealed class ReconEngineTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static long _next = 1;

    private static StoredBankRow Bank(string date, decimal cost, string? description = null, string account = "Main account", string currency = "EUR", int valueOffset = 0)
    {
        var d = DateOnly.ParseExact(date, "dd-MM-yyyy");
        return new StoredBankRow(_next++, account, currency, d, d.AddDays(valueOffset), 1000m, cost, 1000m + cost, description, 1, 2);
    }

    private static StoredCostRow Cost(string date, decimal cost, string description = "Groceries", string category = "Food", string categories2 = "",
        string currency = "EUR") =>
        new(_next++, DateOnly.ParseExact(date, "dd-MM-yyyy"), description, category, categories2, cost, currency, "Alex", "", null, null, 1, 2);

    private static ReconMatch Match(ReconKind kind, IEnumerable<StoredBankRow> bank, IEnumerable<StoredCostRow> costs, bool reversed = false) =>
        new(_next++, kind, bank.Select(b => b.Id).ToList(), costs.Select(c => c.Id).ToList(), "", false, T, reversed ? T : null);

    private static string Name(string key) => key;

    private static IReadOnlyList<ReconSuggestion> Suggest(IReadOnlyList<StoredBankRow> bank, IReadOnlyList<StoredCostRow> costs,
        params ReconMatch[] matches) =>
        ReconSuggester.Suggest(bank, costs, ReconState.Build(bank, costs, matches), Name);

    [Fact]
    public void Exact_amount_close_in_date_is_a_one_to_one_suggestion()
    {
        var b = Bank("10-09-2026", -54.20m, "Example Supermarket");
        var c = Cost("09-09-2026", 54.20m, "Weekly groceries");
        var far = Cost("20-09-2026", 54.20m);
        var s = Assert.Single(Suggest([b], [c, far]));
        Assert.Equal(ReconKind.CostMatch, s.Kind);
        Assert.Equal([c.Id], s.Costs.Select(x => x.Id));
        Assert.Equal(SuggestionConfidence.High, s.Confidence);
        Assert.Contains("1 day apart", s.Reason);
    }

    [Fact]
    public void Value_date_also_counts_for_the_day_distance()
    {
        var b = Bank("01-09-2026", -20m, valueOffset: 9);
        var c = Cost("11-09-2026", 20m);
        Assert.Equal(1, ReconSuggester.DaysApart(b, c));
        Assert.Single(Suggest([b], [c]));
    }

    [Fact]
    public void Different_currency_or_amount_is_never_suggested()
    {
        var b = Bank("10-09-2026", -49.00m);
        Assert.Empty(Suggest([b], [Cost("10-09-2026", 49.00m, currency: "USD"), Cost("10-09-2026", 49.01m)]));
    }

    [Fact]
    public void A_refund_in_the_bank_matches_a_negative_costs_row()
    {
        var b = Bank("18-09-2026", 39.95m, "Shoe shop refund");
        var c = Cost("18-09-2026", -39.95m, "Returned shoes");
        Assert.Equal(ReconKind.CostMatch, Assert.Single(Suggest([b], [c])).Kind);
    }

    [Fact]
    public void Several_costs_rows_adding_up_exactly_become_a_one_to_many_suggestion()
    {
        var b = Bank("12-09-2026", -80.00m);
        var parts = new[] { Cost("12-09-2026", 50.00m), Cost("12-09-2026", 25.50m, "Cleaning", "Household"), Cost("11-09-2026", 4.50m) };
        var other = Cost("30-09-2026", 30.00m);
        var s = Assert.Single(Suggest([b], [.. parts, other]));
        Assert.Equal(parts.Select(p => p.Id).Order(), s.Costs.Select(c => c.Id).Order());
        Assert.Equal(SuggestionConfidence.Medium, s.Confidence);
        Assert.Contains("3 Costs rows add up exactly", s.Reason);
    }

    [Fact]
    public void Ambiguous_combinations_are_low_confidence()
    {
        var b = Bank("12-09-2026", -30.00m);
        var s = Assert.Single(Suggest([b], [Cost("12-09-2026", 10m), Cost("12-09-2026", 20m), Cost("12-09-2026", 10m, "Other")]));
        Assert.Equal(SuggestionConfidence.Low, s.Confidence);
        Assert.Contains("other combination", s.Reason);
    }

    [Fact]
    public void Each_row_is_used_by_one_suggestion_and_competition_lowers_confidence()
    {
        var b1 = Bank("10-09-2026", -12.00m);
        var b2 = Bank("11-09-2026", -12.00m);
        var c = Cost("10-09-2026", 12.00m);
        var s = Assert.Single(Suggest([b1, b2], [c]));
        Assert.Equal(b1.Id, s.Bank[0].Id); // same day scores higher
        Assert.Equal(SuggestionConfidence.Medium, s.Confidence);
        Assert.Contains("other possible match", s.Reason);
    }

    [Fact]
    public void Transfers_between_accounts_are_suggested_as_pairs()
    {
        var o = Bank("27-09-2026", -250m, "Transfer to savings");
        var i = Bank("27-09-2026", 250m, "Transfer from current account", account: "acct-savings");
        var sameAccount = Bank("27-09-2026", 250m);
        var s = Assert.Single(Suggest([o, i, sameAccount], []));
        Assert.Equal(ReconKind.TransferPair, s.Kind);
        Assert.Equal([o.Id, i.Id], s.Bank.Select(b => b.Id));
        Assert.Equal(SuggestionConfidence.High, s.Confidence);
    }

    [Fact]
    public void Decided_and_dismissed_rows_are_not_suggested_again()
    {
        var b = Bank("10-09-2026", -5m);
        var c = Cost("10-09-2026", 5m);
        Assert.Empty(Suggest([b], [c], Match(ReconKind.Dismissed, [b], [c])));
        Assert.Empty(Suggest([b], [c], Match(ReconKind.BankOnly, [b], [])));
        Assert.Single(Suggest([b], [c], Match(ReconKind.BankOnly, [b], [], reversed: true)));
    }

    [Fact]
    public void A_decision_on_a_removed_row_is_broken_and_frees_nothing_else()
    {
        var b = Bank("10-09-2026", -5m);
        var c = Cost("10-09-2026", 5m);
        var gone = Cost("10-09-2026", 1m);
        var m = Match(ReconKind.CostMatch, [b], [c, gone]);
        var state = ReconState.Build([b], [c], [m]);
        Assert.Equal([m], state.Broken);
        Assert.True(state.NeedsReview(b));
        Assert.True(state.NeedsReview(c));
    }

    [Fact]
    public void Summary_counts_each_payment_once_and_the_bank_amount_wins()
    {
        // D67: bank 100, Costs rows 95 → 95 by category + 5 unexplained difference = 100.
        var pay = Bank("10-09-2026", -100m);
        var c1 = Cost("09-09-2026", 60m, category: "Food");
        var c2 = Cost("10-09-2026", 35m, category: "Household");
        var bankOnly = Bank("11-09-2026", -20m);
        var cashToCosts = Bank("12-09-2026", -50m);
        var cashSpent = Bank("13-09-2026", -30m);
        var cashPurchase = Cost("12-09-2026", 15m, category: "Food");
        var salary = Bank("01-09-2026", 2000m);
        var open = Bank("14-09-2026", -7m);
        var openCost = Cost("15-09-2026", 3m);
        var transferOut = Bank("27-09-2026", -250m);
        var transferIn = Bank("27-09-2026", 250m, account: "acct-savings");
        var october = Bank("01-10-2026", -99m);
        var bank = new[] { pay, bankOnly, cashToCosts, cashSpent, salary, open, transferOut, transferIn, october };
        var costs = new[] { c1, c2, cashPurchase, openCost };
        var state = ReconState.Build(bank, costs,
        [
            Match(ReconKind.CostMatch, [pay], [c1, c2]), Match(ReconKind.BankOnly, [bankOnly], []),
            Match(ReconKind.CashToCosts, [cashToCosts], []), Match(ReconKind.CashSpent, [cashSpent], []),
            Match(ReconKind.IndependentCost, [], [cashPurchase]), Match(ReconKind.TransferPair, [transferOut, transferIn], []),
        ]);
        var sep = ReconReport.Build(bank, costs, new Dictionary<long, IReadOnlyList<CostSplit>>(), state, new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30));
        var eur = Assert.Single(sep.Currencies);
        Assert.Equal(2250m, eur.BankIn);
        Assert.Equal(100m + 20m + 50m + 30m + 7m + 250m, eur.BankOut);
        Assert.Equal(250m, eur.TransfersBetweenAccounts);
        Assert.Equal(113m, eur.DetailedCosts);
        Assert.Equal(95m, eur.FromMatchedCosts);
        Assert.Equal(5m, eur.FromDifferences);
        Assert.Equal(20m, eur.FromBankOnly);
        Assert.Equal(15m, eur.FromIndependentCosts);
        Assert.Equal(30m, eur.FromCashSpent);
        Assert.Equal(165m, eur.ConfirmedSpending);
        Assert.Equal(300m, eur.NotSpending); // cash to Costs (50) + transfer out (250)
        Assert.Equal((1, 7m, 1, 3m), (eur.OpenBank, eur.OpenBankAmount, eur.OpenCosts, eur.OpenCostsAmount));
        Assert.True(eur.IsProvisional);
        Assert.Equal(75m, sep.Categories.Single(l => l.Category == "Food").Amount);
        Assert.Equal(5m, sep.Categories.Single(l => l.Category == ReconReport.DifferenceCategory).Amount);
        Assert.Equal(sep.Categories.Sum(l => l.Amount), eur.ConfirmedSpending);
    }

    [Fact]
    public void Splits_are_used_for_categories_and_currencies_are_never_mixed()
    {
        var c = Cost("10-09-2026", 30m, category: "Shop");
        var usd = Cost("10-09-2026", 49m, currency: "USD", category: "Education");
        var state = ReconState.Build([], [c, usd],
            [Match(ReconKind.IndependentCost, [], [c]), Match(ReconKind.IndependentCost, [], [usd])]);
        var splits = new Dictionary<long, IReadOnlyList<CostSplit>>
        {
            [c.Id] = [new CostSplit(1, 20m, "Food", "", ""), new CostSplit(2, 10m, "Household", "", "")],
        };
        var s = ReconReport.Build([], [c, usd], splits, state, null, null);
        Assert.Equal(["EUR", "USD"], s.Currencies.Select(x => x.Currency));
        Assert.False(s.Currencies[0].IsProvisional);
        Assert.Equal([("EUR", "Food", 20m), ("EUR", "Household", 10m), ("USD", "Education", 49m)],
            s.Categories.Select(l => (l.Currency, l.Category, l.Amount)));
    }

    [Fact]
    public void Checks_report_broken_decisions_differences_and_foreign_currencies()
    {
        var pay = Bank("10-09-2026", -100m);
        var c = Cost("10-09-2026", 90m);
        var usd = Cost("11-09-2026", 49m, currency: "USD");
        var broken = Match(ReconKind.BankOnly, [Bank("01-01-2026", -1m)], []);
        var state = ReconState.Build([pay], [c, usd], [Match(ReconKind.CostMatch, [pay], [c]), broken]);
        var checks = ReconChecks.Run([pay], [c, usd], [AccountRules.DefaultProfile()], state);
        Assert.Contains(checks, x => x.Severity == CheckSeverity.Warning && x.MatchId == broken.Id);
        Assert.Contains(checks, x => x.Text.Contains("differ by € 10,00"));
        Assert.Contains(checks, x => x.Text.Contains("in USD"));
    }

    [Fact]
    public void Validation_refuses_wrong_shapes_and_rows_already_reconciled()
    {
        var b = Bank("10-09-2026", -5m);
        var inc = Bank("10-09-2026", 5m);
        var c = Cost("10-09-2026", 5m);
        var usd = Cost("10-09-2026", 5m, currency: "USD");
        var bank = new[] { b, inc }.ToDictionary(x => x.Id);
        var costs = new[] { c, usd }.ToDictionary(x => x.Id);
        ReconRequest R(ReconKind k, long[] bi, long[] ci) => new(k, bi, ci);
        void Refused(ReconRequest r, ISet<long>? tb = null) =>
            Assert.Throws<ReconRuleException>(() => ReconRules.Validate(r, bank, costs, tb ?? new HashSet<long>(), new HashSet<long>()));

        Refused(R(ReconKind.CostMatch, [b.Id], []));
        Refused(R(ReconKind.CostMatch, [b.Id], [usd.Id]));
        Refused(R(ReconKind.TransferPair, [b.Id, inc.Id], [])); // same account
        Refused(R(ReconKind.CashToCosts, [inc.Id], []));        // money coming in
        Refused(R(ReconKind.IndependentCost, [], [c.Id, usd.Id]));
        Refused(R(ReconKind.BankOnly, [b.Id], []), new HashSet<long> { b.Id });
        Refused(R(ReconKind.BankOnly, [999], []));
        var ok = ReconRules.Validate(new ReconRequest(ReconKind.CostMatch, [b.Id], [c.Id, c.Id], "  tip   included "), bank, costs, new HashSet<long>(), new HashSet<long>());
        Assert.Equal([c.Id], ok.CostIds);
        Assert.Equal("tip included", ok.Note);
    }
}
