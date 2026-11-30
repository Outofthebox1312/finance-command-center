using FinanceCommandCenter.Core.Costs;
using FinanceCommandCenter.Core.History;
using FinanceCommandCenter.Presentation.Demo;
using static FinanceCommandCenter.Tests.History.HistoryWorkbooks;

namespace FinanceCommandCenter.Tests.Costs;

/// <summary>Costs management rules (Phase 4), required from both the encrypted store and the demo store.</summary>
public abstract class CostsStoreContractTests : IDisposable
{
    protected static readonly DateTimeOffset T1 = new(2026, 11, 1, 9, 0, 0, TimeSpan.Zero);
    protected abstract IHistoryStore Store { get; }
    public virtual void Dispose() => GC.SuppressFinalize(this);

    private IReadOnlyList<StoredCostRow> Imported()
    {
        Store.ApplyImport(HistoryMatcher.Plan(Preview([], ThreeCosts), Store), T1);
        return Store.LoadCosts();
    }

    [Fact]
    public void Bulk_category_edit_sets_corrections_and_keeps_the_excel_values()
    {
        var rows = Imported();
        var coffees = rows.Where(r => r.Description == "Coffee").Select(r => r.Id).ToList();
        var revision = Store.GetRevision();
        Store.SetCategoryOverrides(coffees, "  Food ", "Coffee  bar", T1);
        Assert.All(Store.LoadCosts().Where(r => coffees.Contains(r.Id)), r =>
        {
            Assert.Equal(("Food", "Coffee bar"), (r.EffectiveCategory, r.EffectiveCategories2));
            Assert.Equal(("Leisure", "Going out"), (r.Category, r.Categories2)); // Excel values kept (D10)
        });
        Assert.Equal(revision + 1, Store.GetRevision());

        // Setting the Excel value again removes the correction; resetting does the same.
        Store.SetCategoryOverrides([coffees[0]], "Leisure", "Going out", T1);
        Assert.False(Store.LoadCosts().Single(r => r.Id == coffees[0]).HasOverride);
        Store.SetCategoryOverrides([coffees[1]], null, null, T1);
        Assert.All(Store.LoadCosts(), r => Assert.False(r.HasOverride));
    }

    [Fact]
    public void A_correction_made_in_the_app_is_kept_when_the_same_workbook_is_imported_again()
    {
        var rows = Imported();
        Store.SetCategoryOverrides([rows[0].Id], "Household", "", T1);
        var plan = HistoryMatcher.Plan(Preview([], ThreeCosts), Store);
        Assert.All(plan.Costs, r => Assert.Equal(MatchKind.PreviouslyImported, r.Kind));
        Store.ApplyImport(plan, T1);
        Assert.Equal("Household", Store.LoadCosts().Single(r => r.Id == rows[0].Id).EffectiveCategory);
    }

    [Fact]
    public void Empty_category_is_refused()
    {
        var rows = Imported();
        Assert.Throws<CostRuleException>(() => Store.SetCategoryOverrides([rows[0].Id], " ", "x", T1));
    }

    [Fact]
    public void Tags_ignore_capitals_reuse_the_existing_spelling_and_can_be_removed()
    {
        var rows = Imported();
        Store.AddTag([rows[0].Id], "Holiday 2026", T1);
        Store.AddTag([rows[0].Id, rows[1].Id], "holiday  2026", T1); // same tag
        var tags = Store.LoadTags();
        Assert.Equal(["Holiday 2026"], tags[rows[0].Id]);
        Assert.Equal(["Holiday 2026"], tags[rows[1].Id]);
        Store.AddTag([rows[1].Id], "Shared", T1);
        Assert.Equal(["Holiday 2026", "Shared"], Store.LoadTags()[rows[1].Id]);

        Store.RemoveTag([rows[0].Id, rows[1].Id], "HOLIDAY 2026", T1);
        Assert.False(Store.LoadTags().ContainsKey(rows[0].Id));
        Assert.Equal(["Shared"], Store.LoadTags()[rows[1].Id]);
        Assert.Throws<CostRuleException>(() => Store.AddTag([rows[0].Id], "   ", T1));
    }

    [Fact]
    public void A_split_must_add_up_exactly_and_can_be_removed()
    {
        var groceries = Imported().Single(r => r.Description == "Weekly groceries"); // 54,20
        var ex = Assert.Throws<CostRuleException>(() => Store.SetSplit(groceries.Id,
            [new(1, 40m, "Groceries", "Supermarket", ""), new(2, 14.10m, "Household", "Cleaning", "")], T1));
        Assert.Contains("difference € 0,10", ex.Message);
        Assert.Throws<CostRuleException>(() => Store.SetSplit(groceries.Id, [new(1, 54.20m, "Groceries", "", "")], T1));
        Assert.Throws<CostRuleException>(() => Store.SetSplit(groceries.Id,
            [new(1, 54.195m, "Groceries", "", ""), new(2, 0.005m, "Household", "", "")], T1));

        Store.SetSplit(groceries.Id, [new(7, 40m, "Groceries", "Supermarket", " food "), new(9, 14.20m, "Household", "Cleaning", "")], T1);
        var parts = Store.LoadSplits()[groceries.Id];
        Assert.Equal([1, 2], parts.Select(p => p.PartNo));         // renumbered
        Assert.Equal("food", parts[0].Note);
        Assert.Equal(54.20m, parts.Sum(p => p.Amount));
        Assert.Equal(54.20m, Store.LoadCosts().Single(r => r.Id == groceries.Id).Cost); // the purchase itself is unchanged

        Store.SetSplit(groceries.Id, [], T1);
        Assert.Empty(Store.LoadSplits());
    }

    [Fact]
    public void A_refund_can_be_split_into_negative_parts()
    {
        Store.ApplyImport(HistoryMatcher.Plan(Preview([], [new C("05-09-2026", "Returned shoes", -60m, "Clothing", "Shoes")]), Store), T1);
        var refund = Store.LoadCosts().Single();
        Store.SetSplit(refund.Id, [new(1, -50m, "Clothing", "Shoes", ""), new(2, -10m, "Clothing", "Socks", "")], T1);
        Assert.Equal(2, Store.LoadSplits()[refund.Id].Count);
    }

    [Fact]
    public void Categories_list_counts_effective_categories_split_parts_and_created_ones()
    {
        var rows = Imported();
        Store.SetCategoryOverrides([rows[1].Id], "Food", "Coffee", T1);
        Store.SetSplit(rows[0].Id, [new(1, 50m, "Groceries", "Supermarket", ""), new(2, 4.20m, "Household", "Cleaning", "")], T1);
        Store.CreateCategory("Gifts", "", T1);
        Assert.Throws<CostRuleException>(() => Store.CreateCategory("gifts", "", T1));
        Assert.Throws<CostRuleException>(() => Store.CreateCategory("leisure", "going OUT", T1)); // already in use

        var cats = Store.ListCategories();
        Assert.Contains(cats, c => c is { Category: "Food", Categories2: "Coffee", Purchases: 1, CreatedInApp: false });
        Assert.Contains(cats, c => c is { Category: "Leisure", Categories2: "Going out", Purchases: 1 });
        Assert.Contains(cats, c => c is { Category: "Household", Categories2: "Cleaning", Purchases: 1 });
        Assert.Contains(cats, c => c is { Category: "Gifts", Purchases: 0, CreatedInApp: true });
        Assert.Equal(["Food", "Gifts", "Groceries", "Household", "Leisure"], cats.Select(c => c.Category));
    }

    [Fact]
    public void Merchant_rules_normalise_descriptions_longest_pattern_first()
    {
        var a = Store.AddMerchantRule("coffee", "Coffee bar", T1);
        Store.AddMerchantRule("coffee to go", "Station kiosk", T1);
        Assert.Throws<CostRuleException>(() => Store.AddMerchantRule("COFFEE", "x", T1));
        var rules = Store.ListMerchantRules();
        Assert.Equal("Station kiosk", CostRules.MerchantFor("Coffee  TO GO 0815", rules));
        Assert.Equal("Coffee bar", CostRules.MerchantFor("Morning coffee", rules));
        Assert.Equal("Weekly groceries", CostRules.MerchantFor(" Weekly   groceries ", rules));
        Store.RemoveMerchantRule(a.Id, T1);
        Assert.Single(Store.ListMerchantRules());
    }

    [Fact]
    public void Tags_and_splits_of_rolled_back_purchases_are_not_shown()
    {
        var rows = Imported();
        Store.AddTag([rows[0].Id], "Trip", T1);
        Store.Rollback(Store.ListBatches().Single().Id, T1);
        Assert.Empty(Store.LoadTags());
        Assert.Empty(Store.ListCategories());
    }
}

public sealed class InMemoryCostsStoreTests : CostsStoreContractTests
{
    protected override IHistoryStore Store { get; } = new InMemoryHistoryStore();
}

public sealed class SqliteCostsStoreTests : CostsStoreContractTests
{
    private readonly TempDirectory _dir = new();
    private readonly Core.Storage.IUnlockedSession _session;

    public SqliteCostsStoreTests() =>
        _session = TestSupport.NewVault(_dir).CreateAsync(TestSupport.GoodPassword).GetAwaiter().GetResult();

    protected override IHistoryStore Store => _session.History;

    public override void Dispose()
    {
        _session.Dispose();
        _dir.Dispose();
        base.Dispose();
    }
}
