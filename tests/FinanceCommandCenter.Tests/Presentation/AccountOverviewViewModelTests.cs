using FinanceCommandCenter.Core.Accounts;
using FinanceCommandCenter.Presentation.Demo;
using FinanceCommandCenter.Presentation.ViewModels;

namespace FinanceCommandCenter.Tests.Presentation;

public class AccountOverviewViewModelTests
{
    private static async Task<(InMemoryHistoryStore Store, ImportCentreViewModel Import, AccountOverviewViewModel Accounts)> Setup()
    {
        var store = new InMemoryHistoryStore();
        var import = new ImportCentreViewModel(isDemo: true, picker: null, store);
        var accounts = new AccountOverviewViewModel(store);
        import.HistoryChanged += (_, _) => accounts.Refresh();
        accounts.AccountsChanged += (_, _) => import.RefreshAccounts();
        await import.LoadSampleCommand.ExecuteAsync("clean");
        import.ApproveCommand.Execute(null);
        return (store, import, accounts);
    }

    [Fact]
    public async Task Shows_one_card_with_the_latest_reliable_balance()
    {
        var (store, _, vm) = await Setup();
        var card = Assert.Single(vm.Accounts);
        Assert.Equal("Main account", card.Name);
        Assert.True(card.IsReliable);
        var expected = AccountBalances.Calculate(store.ListAccounts()[0], store.LoadBank()).LatestBalance!.Value;
        Assert.Equal(Core.Formatting.DutchFormat.Money(expected), card.Balance);
        Assert.Contains("Current account", card.Subtitle);
        Assert.False(vm.HasGroupTotals); // one account: nothing to total
        Assert.False(vm.HasDiscrepancies);
        Assert.StartsWith("No balance discrepancies", vm.DiscrepancyLine);
    }

    [Fact]
    public async Task Adding_a_savings_account_and_importing_into_it()
    {
        var (_, import, vm) = await Setup();
        vm.NewAccountCommand.Execute(null);
        Assert.True(vm.IsEditing);
        vm.EditName = "Savings";
        vm.EditType = vm.TypeOptions.Single(t => t.Value == AccountType.Savings);
        vm.EditGroup = "Family";
        vm.SaveAccountCommand.Execute(null);
        Assert.False(vm.IsEditing);
        Assert.Equal(2, vm.Accounts.Count);
        Assert.True(import.HasSeveralAccounts);   // Import Centre was told

        import.SelectedAccount = import.Accounts.Single(a => a.Name == "Savings");
        await import.LoadSampleCommand.ExecuteAsync("savings");
        Assert.Contains("bank sheet goes to: Savings", import.FileLine);
        Assert.All(import.Plan!.Bank, r => Assert.Equal(Core.History.MatchKind.New, r.Kind));
        import.ApproveCommand.Execute(null);

        var savings = vm.Accounts.Single(a => a.Name == "Savings");
        Assert.Equal("€ 7.065,30", savings.Balance); // 5000 + 7 × 150 + 4 × 250 + interest 0,85 × (3+6+9) = 15,30
        Assert.True(vm.HasGroupTotals);
        Assert.Contains(vm.GroupTotals, g => g.Group == "Family" && g.Total == "€ 7.065,30");
        Assert.False(savings.CanRemove);             // it has transactions now

        vm.SelectedFilter = vm.FilterOptions.Single(f => f.Label == "Savings");
        Assert.All(vm.Rows, r => Assert.Equal("Savings", r.Account));
        vm.SearchText = "interest";
        Assert.Equal(3, vm.Rows.Count);
        vm.SearchText = "2,55";                       // amount search, Dutch notation
        Assert.Single(vm.Rows);
    }

    [Fact]
    public async Task Editor_shows_rule_messages_and_locks_currency_when_there_are_transactions()
    {
        var (_, _, vm) = await Setup();
        vm.EditCommand.Execute(vm.Accounts[0]);
        Assert.False(vm.CanEditCurrency);
        Assert.Contains("cannot be changed", vm.CurrencyNote);

        vm.NewAccountCommand.Execute(null);
        vm.EditName = "main account";
        vm.SaveAccountCommand.Execute(null);
        Assert.True(vm.IsEditing);
        Assert.Contains("already an account", vm.EditError);
    }

    [Fact]
    public async Task Removing_an_empty_account_needs_confirmation()
    {
        var (_, _, vm) = await Setup();
        vm.NewAccountCommand.Execute(null);
        vm.EditName = "Cash";
        vm.SaveAccountCommand.Execute(null);
        var cash = vm.Accounts.Single(a => a.Name == "Cash");
        Assert.True(cash.CanRemove);
        vm.AskRemoveCommand.Execute(cash);
        Assert.True(vm.HasPendingRemoval);
        vm.ConfirmRemoveCommand.Execute(null);
        Assert.Single(vm.Accounts);
    }

    [Fact]
    public async Task Making_another_account_default_preselects_it_for_imports()
    {
        var (store, _, vm) = await Setup();
        vm.NewAccountCommand.Execute(null);
        vm.EditName = "Joint";
        vm.SaveAccountCommand.Execute(null);
        vm.MakeDefaultCommand.Execute(vm.Accounts.Single(a => a.Name == "Joint"));
        Assert.Equal("Joint", vm.Accounts[0].Name);
        var fresh = new ImportCentreViewModel(isDemo: true, picker: null, store);
        Assert.Equal("Joint", fresh.SelectedAccount!.Name);
    }

    [Fact]
    public async Task A_gap_in_the_history_is_reported_as_a_discrepancy()
    {
        var store = new InMemoryHistoryStore();
        var import = new ImportCentreViewModel(isDemo: true, picker: null, store);
        await import.LoadSampleCommand.ExecuteAsync("problems"); // contains a balance break
        import.ApproveCommand.Execute(null);
        var vm = new AccountOverviewViewModel(store);
        Assert.True(vm.HasDiscrepancies);
        Assert.Contains(vm.Discrepancies, d => d.Text.Contains("difference"));
        Assert.True(vm.Accounts[0].HasWarnings);
    }
}
