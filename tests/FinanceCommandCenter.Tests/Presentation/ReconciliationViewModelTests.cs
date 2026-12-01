using FinanceCommandCenter.Core.Accounts;
using FinanceCommandCenter.Core.History;
using FinanceCommandCenter.Core.Import;
using FinanceCommandCenter.Core.Reconciliation;
using FinanceCommandCenter.Presentation.Demo;
using FinanceCommandCenter.Presentation.ViewModels;

namespace FinanceCommandCenter.Tests.Presentation;

/// <summary>The Reconciliation Centre screen logic on the made-up demo workbooks.</summary>
public sealed class ReconciliationViewModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static InMemoryHistoryStore Store(bool withSavings)
    {
        var store = new InMemoryHistoryStore();
        void Import(byte[] content, BankProfile profile) =>
            store.ApplyImport(HistoryMatcher.Plan(ImportAnalyzer.Analyze(content, "sample.xlsx", profile, Now), store), Now);
        Import(SampleWorkbooks.Clean(), BankProfile.Default);
        if (withSavings)
        {
            var savings = store.AddAccount(new AccountProfileInput("Savings", "EUR", AccountType.Savings, ""), Now);
            Import(SampleWorkbooks.Savings(), savings.ToBankProfile());
        }
        return store;
    }

    [Fact]
    public void Suggestions_cover_receipts_split_payments_and_transfers_and_need_confirmation()
    {
        var store = Store(withSavings: true);
        var vm = new ReconciliationViewModel(store);
        Assert.True(vm.HasSuggestions);
        Assert.Empty(store.ListReconMatches()); // nothing confirmed automatically
        var kinds = vm.Suggestions.Select(s => s.Suggestion).ToList();
        Assert.Equal(3, kinds.Count(s => s.Kind == ReconKind.TransferPair));
        Assert.True(kinds.Count(s => s.Kind == ReconKind.CostMatch && s.Costs.Count == 1) >= 6); // receipt + energy bill per month
        Assert.True(kinds.Count(s => s.Kind == ReconKind.CostMatch && s.Costs.Count == 2) >= 3);
        Assert.Contains("still to review", vm.StatusLine);

        vm.SelectHighConfidenceCommand.Execute(null);
        var high = vm.SelectedSuggestionCount;
        Assert.True(high >= 9);
        vm.ConfirmSelectedSuggestionsCommand.Execute(null);
        Assert.Equal($"{high} suggestion(s) confirmed.", vm.Message);
        Assert.Equal(high, store.ListReconMatches().Count);
        Assert.All(store.ListReconMatches(), m => Assert.True(m.FromSuggestion));
        Assert.DoesNotContain(vm.Suggestions, s => s.Suggestion.Confidence == SuggestionConfidence.High);
    }

    [Fact]
    public void Dismissed_suggestions_disappear_and_can_be_undone_in_history()
    {
        var vm = new ReconciliationViewModel(Store(withSavings: false));
        var first = vm.Suggestions[0];
        var count = vm.Suggestions.Count;
        vm.DismissSuggestionCommand.Execute(first);
        Assert.Equal(count - 1, vm.Suggestions.Count);
        var line = Assert.Single(vm.History);
        Assert.Equal("Suggestion dismissed", line.Kind);
        vm.UndoCommand.Execute(line);
        Assert.Equal(count, vm.Suggestions.Count);
        Assert.StartsWith("Undone", vm.History.Single().Status);
    }

    [Fact]
    public void Cash_withdrawal_and_cash_purchases_are_handled_per_case()
    {
        var store = Store(withSavings: false);
        var vm = new ReconciliationViewModel(store);
        vm.SelectedBank = vm.BankToReview.Single(b => b.Description == "Cash withdrawal - Demo ATM");
        Assert.True(vm.SelectedBankIsWithdrawal);
        vm.MarkCashToCostsCommand.Execute(null);
        Assert.Contains("cash withdrawal (purchases in costs)", vm.Message);
        Assert.DoesNotContain(vm.BankToReview, b => b.Description == "Cash withdrawal - Demo ATM");

        vm.CostsSearch = "paid in cash";
        Assert.Equal(2, vm.CostsToReview.Count);
        vm.SelectAllCostsCommand.Execute(null);
        Assert.Equal(2, vm.SelectedCostsCount);
        vm.MarkIndependentCommand.Execute(null);
        Assert.Equal("2 Costs row(s) marked as paid outside these accounts.", vm.Message);
        Assert.Empty(vm.CostsToReview);

        vm.SelectedPeriod = vm.Periods.Single(p => p.Label == "September 2026");
        Assert.Contains(vm.SummaryLines, l => l.Label.Contains("Paid outside these accounts") && l.Value == "€ 34,50");
        Assert.Contains(vm.SummaryLines, l => l.Label.Contains("Not counted as spending") && l.Value == "€ 40,00");
        Assert.True(vm.IsProvisional);
        Assert.StartsWith("Provisional:", vm.ProvisionalLine);
    }

    [Fact]
    public void Manual_match_shows_the_difference_and_the_bank_amount_wins()
    {
        var store = Store(withSavings: false);
        var vm = new ReconciliationViewModel(store);
        vm.SelectedBank = vm.BankToReview.First(b => b.Description == "Rent - Sample Housing");
        Assert.True(vm.HasCandidates);
        var candidate = vm.CostCandidates[0];
        candidate.IsSelected = true;
        Assert.Contains("Difference with the bank", vm.CandidateTotalLine);
        vm.MatchNote = "deposit included";
        vm.MatchSelectedCostsCommand.Execute(null);
        Assert.Equal("Bank payment matched to its Costs rows.", vm.Message);

        var match = Assert.Single(store.ListReconMatches());
        Assert.Equal("deposit included", match.Note);
        Assert.Contains(vm.History.Single().Rows.Split('\n'), r => r.StartsWith("Difference: "));
        Assert.Contains(vm.Checks, c => c.Text.Contains("unexplained difference"));
        var difference = 1150.00m - candidate.Record.Cost;
        Assert.Contains(vm.CategoryLines, l => l.Category == ReconReport.DifferenceCategory && l.Amount == Core.Formatting.DutchFormat.Money(difference));
    }

    [Fact]
    public void Wrong_actions_explain_what_to_do()
    {
        var vm = new ReconciliationViewModel(Store(withSavings: false));
        vm.MarkBankOnlyCommand.Execute(null);
        Assert.Equal("Select a bank payment first.", vm.ErrorMessage);
        vm.SelectedBank = vm.BankToReview[0];
        vm.MatchSelectedCostsCommand.Execute(null);
        Assert.Contains("Tick at least one Costs row", vm.ErrorMessage);
        vm.MarkIndependentCommand.Execute(null);
        Assert.Contains("Tick the Costs rows", vm.ErrorMessage);
    }

    [Fact]
    public void Transfer_pairing_by_hand_and_empty_history()
    {
        Assert.Contains("Nothing to reconcile yet", new ReconciliationViewModel(new InMemoryHistoryStore()).StatusLine);
        var store = Store(withSavings: true);
        var vm = new ReconciliationViewModel(store);
        vm.SelectedBank = vm.BankToReview.First(b => b.Description == "Transfer to savings (sample)");
        Assert.True(vm.HasTransferCandidates);
        vm.PairTransferCommand.Execute(vm.TransferCandidates[0]);
        Assert.Equal("Transfer between your accounts paired.", vm.Message);
        var m = Assert.Single(store.ListReconMatches());
        Assert.Equal(ReconKind.TransferPair, m.Kind);
        Assert.Equal(2, m.BankIds.Count);
    }
}
