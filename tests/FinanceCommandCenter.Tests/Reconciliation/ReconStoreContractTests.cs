using FinanceCommandCenter.Core.History;
using FinanceCommandCenter.Core.Reconciliation;
using FinanceCommandCenter.Presentation.Demo;
using static FinanceCommandCenter.Tests.History.HistoryWorkbooks;

namespace FinanceCommandCenter.Tests.Reconciliation;

/// <summary>Reconciliation storage rules (Phase 5), required from both the encrypted store and the demo store.</summary>
public abstract class ReconStoreContractTests : IDisposable
{
    protected static readonly DateTimeOffset T1 = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    protected static readonly DateTimeOffset T2 = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    protected abstract IHistoryStore Store { get; }
    public virtual void Dispose() => GC.SuppressFinalize(this);

    private static readonly B[] Bank =
    [
        new("01-09-2026", 20260901, 1000.00m, 2000.00m, "Salary (sample)"),
        new("03-09-2026", 20260903, 3000.00m, -54.20m, "Example Supermarket"),
        new("04-09-2026", 20260904, 2945.80m, -6.20m, "Corner cafe"),
        new("05-09-2026", 20260905, 2939.60m, -40.00m, "Cash withdrawal"),
    ];

    private (IReadOnlyList<StoredBankRow> Bank, IReadOnlyList<StoredCostRow> Costs) Imported()
    {
        Store.ApplyImport(HistoryMatcher.Plan(Preview(Bank, ThreeCosts), Store), T1);
        return (Store.LoadBank(), Store.LoadCosts());
    }

    private static long Id(IEnumerable<StoredBankRow> rows, string description) => rows.Single(r => r.Description == description).Id;

    [Fact]
    public void Decisions_are_saved_together_and_never_change_the_imported_rows()
    {
        var (bank, costs) = Imported();
        var revision = Store.GetRevision();
        var coffees = costs.Where(c => c.Description == "Coffee").Select(c => c.Id).ToList();
        var saved = Store.AddReconMatches(
        [
            new(ReconKind.CostMatch, [Id(bank, "Example Supermarket")], [costs.Single(c => c.Description == "Weekly groceries").Id], "", FromSuggestion: true),
            new(ReconKind.CostMatch, [Id(bank, "Corner cafe")], coffees, " two  coffees "),
            new(ReconKind.CashToCosts, [Id(bank, "Cash withdrawal")], []),
        ], T1);
        Assert.Equal(3, saved.Count);
        var list = Store.ListReconMatches();
        Assert.Equal(saved.Select(m => m.Id), list.Select(m => m.Id));
        Assert.Equal(coffees.Order(), list[1].CostIds);
        Assert.Equal("two coffees", list[1].Note);
        Assert.True(list[0].FromSuggestion);
        Assert.All(list, m => Assert.True(m.IsActive));
        Assert.Equal(bank, Store.LoadBank());
        Assert.Equal(costs, Store.LoadCosts());
        Assert.Equal(revision, Store.GetRevision()); // import matching does not depend on reconciliation
    }

    [Fact]
    public void A_row_can_only_be_in_one_active_decision_and_a_failed_batch_saves_nothing()
    {
        var (bank, costs) = Imported();
        var pay = Id(bank, "Example Supermarket");
        Store.AddReconMatches([new(ReconKind.BankOnly, [pay], [])], T1);
        var ex = Assert.Throws<ReconRuleException>(() => Store.AddReconMatches(
        [
            new(ReconKind.IndependentCost, [], [costs[0].Id]),
            new(ReconKind.CostMatch, [pay], [costs[1].Id]),
        ], T1));
        Assert.Contains("already reconciled", ex.Message);
        Assert.Single(Store.ListReconMatches()); // the first request of the failed batch was not kept

        // The same row twice inside one batch is refused too.
        Assert.Throws<ReconRuleException>(() => Store.AddReconMatches(
            [new(ReconKind.IndependentCost, [], [costs[0].Id]), new(ReconKind.IndependentCost, [], [costs[0].Id])], T1));
    }

    [Fact]
    public void Undo_keeps_the_history_and_frees_the_rows()
    {
        var (bank, _) = Imported();
        var pay = Id(bank, "Example Supermarket");
        var m = Store.AddReconMatches([new(ReconKind.BankOnly, [pay], [])], T1).Single();
        Store.ReverseReconMatch(m.Id, T2);
        var stored = Store.ListReconMatches().Single();
        Assert.Equal(T2, stored.ReversedUtc);
        Assert.Throws<ReconRuleException>(() => Store.ReverseReconMatch(m.Id, T2));
        Store.AddReconMatches([new(ReconKind.CashSpent, [pay], [])], T2);
        Assert.Equal(2, Store.ListReconMatches().Count);
    }

    [Fact]
    public void Dismissed_suggestions_do_not_block_the_rows()
    {
        var (bank, costs) = Imported();
        var pay = Id(bank, "Example Supermarket");
        Store.AddReconMatches([new(ReconKind.Dismissed, [pay], [costs[0].Id])], T1);
        Store.AddReconMatches([new(ReconKind.CostMatch, [pay], [costs[0].Id])], T1);
        var state = ReconState.Build(Store.LoadBank(), Store.LoadCosts(), Store.ListReconMatches());
        Assert.Contains(ReconRules.RowsKey([pay], [costs[0].Id]), state.DismissedKeys);
        Assert.Equal(ReconKind.CostMatch, state.BankDecision[pay].Kind);
    }

    [Fact]
    public void Rolling_back_an_import_breaks_its_decisions_until_they_are_undone()
    {
        var (bank, costs) = Imported();
        var pay = Id(bank, "Example Supermarket");
        var m = Store.AddReconMatches([new(ReconKind.CostMatch, [pay], [costs[0].Id])], T1).Single();
        Store.Rollback(Store.ListBatches().Single().Id, T2);
        Store.ApplyImport(HistoryMatcher.Plan(Preview(Bank, ThreeCosts), Store), T2);
        var state = ReconState.Build(Store.LoadBank(), Store.LoadCosts(), Store.ListReconMatches());
        Assert.Equal([m.Id], state.Broken.Select(x => x.Id));
        Assert.Empty(state.Valid);
        Store.ReverseReconMatch(m.Id, T2);
        Assert.Empty(ReconState.Build(Store.LoadBank(), Store.LoadCosts(), Store.ListReconMatches()).Broken);
    }
}

public sealed class InMemoryReconStoreTests : ReconStoreContractTests
{
    protected override IHistoryStore Store { get; } = new InMemoryHistoryStore();
}

public sealed class SqliteReconStoreTests : ReconStoreContractTests
{
    private readonly TempDirectory _dir = new();
    private readonly Core.Storage.IUnlockedSession _session;

    public SqliteReconStoreTests() =>
        _session = TestSupport.NewVault(_dir).CreateAsync(TestSupport.GoodPassword).GetAwaiter().GetResult();

    protected override IHistoryStore Store => _session.History;

    public override void Dispose()
    {
        _session.Dispose();
        _dir.Dispose();
        base.Dispose();
    }
}
