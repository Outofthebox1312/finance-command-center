using FinanceCommandCenter.Core.Accounts;
using FinanceCommandCenter.Core.History;
using FinanceCommandCenter.Presentation.Demo;
using static FinanceCommandCenter.Tests.History.HistoryWorkbooks;

namespace FinanceCommandCenter.Tests.Accounts;

/// <summary>Account profile rules (Phase 4), required from both the encrypted store and the demo store.</summary>
public abstract class AccountStoreContractTests : IDisposable
{
    protected static readonly DateTimeOffset T1 = new(2026, 11, 1, 9, 0, 0, TimeSpan.Zero);
    protected abstract IHistoryStore Store { get; }
    public virtual void Dispose() => GC.SuppressFinalize(this);

    private static AccountProfileInput Savings => new("Savings", "EUR", AccountType.Savings, "Family");

    [Fact]
    public void A_new_store_has_the_main_account_as_default()
    {
        var a = Assert.Single(Store.ListAccounts());
        Assert.Equal(("Main account", "Main account", "EUR", AccountType.Current, true), (a.Key, a.Name, a.Currency, a.Type, a.IsDefault));
    }

    [Fact]
    public void Accounts_can_be_added_renamed_and_made_default()
    {
        var s = Store.AddAccount(Savings with { Name = "  Savings   pot " }, T1);
        Assert.Equal("Savings pot", s.Name);            // spaces cleaned
        Assert.StartsWith("acct-", s.Key);
        Assert.False(s.IsDefault);

        var renamed = Store.UpdateAccount(s.Id, Savings with { Name = "Holiday savings", Group = "" }, T1);
        Assert.Equal(s.Key, renamed.Key);                // the key never changes
        Store.SetDefaultAccount(s.Id, T1);
        var all = Store.ListAccounts();
        Assert.Equal("Holiday savings", all[0].Name);    // default first
        Assert.Single(all, a => a.IsDefault);
    }

    [Theory]
    [InlineData("", "EUR", "Give the account a name")]
    [InlineData("main ACCOUNT", "EUR", "already an account")]
    [InlineData("Card", "EURO", "three-letter code")]
    [InlineData("Card", "", "three-letter code")]
    public void Invalid_accounts_are_refused_with_a_plain_message(string name, string currency, string message)
    {
        var ex = Assert.Throws<AccountRuleException>(() => Store.AddAccount(new(name, currency, AccountType.CreditCard, ""), T1));
        Assert.Contains(message, ex.Message);
        Assert.Single(Store.ListAccounts());
    }

    [Fact]
    public void Lower_case_currency_is_accepted_as_upper_case()
    {
        Assert.Equal("USD", Store.AddAccount(Savings with { Currency = "usd" }, T1).Currency);
    }

    [Fact]
    public void Currency_cannot_change_once_the_account_has_transactions()
    {
        var main = Store.ListAccounts()[0];
        Store.UpdateAccount(main.Id, new("Main account", "USD", AccountType.Current, ""), T1); // allowed: no rows yet
        Store.UpdateAccount(main.Id, new("Main account", "EUR", AccountType.Current, ""), T1);
        Store.ApplyImport(HistoryMatcher.Plan(Preview(ThreeBank, []), Store), T1);
        var ex = Assert.Throws<AccountRuleException>(() => Store.UpdateAccount(main.Id, new("Main account", "USD", AccountType.Current, ""), T1));
        Assert.Contains("cannot be changed", ex.Message);
        Store.UpdateAccount(main.Id, new("Everyday", "EUR", AccountType.Current, "Personal"), T1); // renaming is fine
        Assert.Equal("Everyday", Store.ListAccounts()[0].Name);
        Assert.All(Store.LoadBank(), r => Assert.Equal("Main account", r.AccountProfile));
    }

    [Fact]
    public void Only_empty_non_default_accounts_can_be_removed()
    {
        var main = Store.ListAccounts()[0];
        Assert.Throws<AccountRuleException>(() => Store.RemoveAccount(main.Id, T1));
        var s = Store.AddAccount(Savings, T1);
        Store.ApplyImport(HistoryMatcher.Plan(Preview(ThreeBank, [], profile: s.ToBankProfile()), Store), T1);
        Assert.Contains("cannot be removed", Assert.Throws<AccountRuleException>(() => Store.RemoveAccount(s.Id, T1)).Message);

        var batch = Store.ListBatches().First();
        Store.Rollback(batch.Id, T1);
        Store.RemoveAccount(s.Id, T1);
        Assert.Single(Store.ListAccounts());
    }

    [Fact]
    public void Each_account_has_its_own_history_and_matching()
    {
        var s = Store.AddAccount(Savings, T1);
        Store.ApplyImport(HistoryMatcher.Plan(Preview(ThreeBank, []), Store), T1);
        // The same rows imported for another account are new there, not duplicates.
        var plan = HistoryMatcher.Plan(Preview(ThreeBank, [], profile: s.ToBankProfile()), Store);
        Assert.All(plan.Bank, r => Assert.Equal(MatchKind.New, r.Kind));
        Store.ApplyImport(plan, T1);
        Assert.Equal(3, Store.LoadBank().Count(r => r.AccountProfile == s.Key));
        Assert.Equal(3, Store.LoadBank().Count(r => r.AccountProfile == "Main account"));
    }

    [Fact]
    public void Account_changes_make_older_import_previews_stale()
    {
        var plan = HistoryMatcher.Plan(Preview(ThreeBank, []), Store);
        Store.AddAccount(Savings, T1);
        Assert.Throws<StaleImportPlanException>(() => Store.ApplyImport(plan, T1));
    }
}

public sealed class InMemoryAccountStoreTests : AccountStoreContractTests
{
    protected override IHistoryStore Store { get; } = new InMemoryHistoryStore();
}

public sealed class SqliteAccountStoreTests : AccountStoreContractTests
{
    private readonly TempDirectory _dir = new();
    private readonly Core.Storage.IUnlockedSession _session;

    public SqliteAccountStoreTests() =>
        _session = TestSupport.NewVault(_dir).CreateAsync(TestSupport.GoodPassword).GetAwaiter().GetResult();

    protected override IHistoryStore Store => _session.History;

    public override void Dispose()
    {
        _session.Dispose();
        _dir.Dispose();
        base.Dispose();
    }
}
