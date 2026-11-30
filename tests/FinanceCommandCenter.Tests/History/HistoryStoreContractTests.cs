using FinanceCommandCenter.Core.History;
using FinanceCommandCenter.Core.Import;
using FinanceCommandCenter.Presentation.Demo;
using static FinanceCommandCenter.Tests.History.HistoryWorkbooks;

namespace FinanceCommandCenter.Tests.History;

/// <summary>
/// The same behaviour is required from the encrypted SQLite store (Windows app) and the in-memory store
/// (online demo). Every test here runs against both.
/// </summary>
public abstract class HistoryStoreContractTests : IDisposable
{
    protected static readonly DateTimeOffset T1 = new(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);
    protected static readonly DateTimeOffset T2 = T1.AddDays(30);
    protected abstract IHistoryStore Store { get; }
    public virtual void Dispose() => GC.SuppressFinalize(this);

    private ImportPlan PlanFor(ImportPreview p) => HistoryMatcher.Plan(p, Store);

    private ImportBatchInfo Import(ImportPreview p, DateTimeOffset? at = null) => Store.ApplyImport(PlanFor(p), at ?? T1);

    [Fact]
    public void First_import_adds_everything_and_records_the_batch()
    {
        var plan = PlanFor(Preview(ThreeBank, ThreeCosts));
        Assert.All(plan.AllRows, r => Assert.Equal(MatchKind.New, r.Kind));
        Assert.Equal(new PlanSummary(3, 3, 0, 0, 0, 0, 0, 0), plan.BankSummary);

        var batch = Store.ApplyImport(plan, T1);
        Assert.Equal((3, 0, 3, 0), (batch.BankAdded, batch.BankUpdated, batch.CostsAdded, batch.CostsUpdated));
        var counts = Store.GetCounts();
        Assert.Equal((3, 3, 1), (counts.BankRows, counts.CostRows, counts.Batches));

        var stored = Store.LoadBank();
        Assert.Equal(-45.10m, stored[2].Cost);           // exact decimal round trip
        Assert.Equal(2154.90m, stored[2].AmountLeft);
        Assert.Equal(new DateOnly(2026, 9, 5), stored[2].TransactionDate);
        Assert.Equal("Rent (sample)", stored[1].Description);
        Assert.Equal("Main account", stored[0].AccountProfile);
        Assert.Equal(batch.Id, stored[0].BatchId);
        Assert.Equal(2, stored[0].SourceRow);             // Excel row number preserved
        Assert.Equal("month.xlsx", Store.ListBatches().Single().FileName);
    }

    [Fact]
    public void Importing_the_same_workbook_again_changes_nothing()
    {
        Import(Preview(ThreeBank, ThreeCosts));
        var again = PlanFor(Preview(ThreeBank, ThreeCosts));
        Assert.All(again.AllRows, r => Assert.Equal(MatchKind.PreviouslyImported, r.Kind));
        Assert.False(again.HasChanges);
        Store.ApplyImport(again, T2);
        Assert.Equal((3, 3), (Store.GetCounts().BankRows, Store.GetCounts().CostRows));
    }

    [Fact]
    public void Identical_purchases_are_counted_by_occurrence_never_collapsed()
    {
        Import(Preview([], ThreeCosts)); // two identical coffees: both kept
        Assert.Equal(2, Store.LoadCosts().Count(c => c.Description == "Coffee"));

        var three = ThreeCosts.Append(ThreeCosts[1]).ToArray();
        var plan = PlanFor(Preview([], three));
        Assert.Equal(3, plan.CostsSummary.PreviouslyImported);
        var extra = Assert.Single(plan.Costs, r => r.Kind == MatchKind.PossibleDuplicate);
        Assert.Equal(RowDecision.Add, extra.Decision);
        Store.ApplyImport(plan, T2);
        Assert.Equal(3, Store.LoadCosts().Count(c => c.Description == "Coffee"));
    }

    [Fact]
    public void An_extra_identical_bank_row_is_an_exact_duplicate_and_skipped_by_default()
    {
        Import(Preview(ThreeBank, []));
        var plan = PlanFor(Preview(ThreeBank.Append(ThreeBank[1]), []));
        var dup = Assert.Single(plan.Bank, r => r.Kind == MatchKind.ExactDuplicate);
        Assert.Equal(RowDecision.Skip, dup.Decision);
        Assert.Equal(1, plan.BankSummary.ExactDuplicates);
        Store.ApplyImport(plan, T2);
        Assert.Equal(3, Store.GetCounts().BankRows);
    }

    [Fact]
    public void Two_identical_bank_rows_in_a_first_import_keep_one_and_ask_about_the_other()
    {
        var plan = PlanFor(Preview([ThreeBank[0], ThreeBank[0]], []));
        Assert.Equal([MatchKind.New, MatchKind.ExactDuplicate], plan.Bank.Select(r => r.Kind));
        plan.Bank[1].Decision = RowDecision.Add; // the user says both are real
        Store.ApplyImport(plan, T1);
        Assert.Equal(2, Store.GetCounts().BankRows);
        // Next month the file still has both: both are previously imported (occurrence-aware).
        Assert.All(PlanFor(Preview([ThreeBank[0], ThreeBank[0]], [])).Bank, r => Assert.Equal(MatchKind.PreviouslyImported, r.Kind));
    }

    [Fact]
    public void Description_added_later_is_proposed_as_a_fill_in_and_can_be_rolled_back()
    {
        Import(Preview(ThreeBank, [], bankDescription: false));
        Assert.All(Store.LoadBank(), r => Assert.Null(r.Description));

        var plan = PlanFor(Preview(ThreeBank, []));
        Assert.All(plan.Bank, r => Assert.Equal(MatchKind.DescriptionFill, r.Kind));
        Assert.All(plan.Bank, r => Assert.Equal(RowDecision.UpdateExisting, r.Decision));
        plan.Bank[2].Decision = RowDecision.KeepExisting;
        var batch = Store.ApplyImport(plan, T2);
        Assert.Equal(2, batch.BankUpdated);
        Assert.Equal(["Salary (sample)", "Rent (sample)", null], Store.LoadBank().Select(r => r.Description));

        var result = Store.Rollback(batch.Id, T2.AddHours(1));
        Assert.Equal(new RollbackResult(batch.Id, 0, 2, 0), result);
        Assert.All(Store.LoadBank(), r => Assert.Null(r.Description));
        Assert.Equal(3, Store.GetCounts().BankRows); // rows from the first import are untouched
    }

    [Fact]
    public void A_different_description_on_the_same_transaction_needs_review_and_is_not_overwritten()
    {
        Import(Preview(ThreeBank, []));
        var changed = ThreeBank.Select((b, i) => i == 1 ? b with { Description = "Rent September (sample)" } : b);
        var plan = PlanFor(Preview(changed, []));
        var row = Assert.Single(plan.Bank, r => r.Kind == MatchKind.PossibleChange);
        Assert.Equal(RowDecision.KeepExisting, row.Decision);
        Assert.Equal(1, plan.BankSummary.PotentialChanges);
        Store.ApplyImport(plan, T2);
        Assert.Equal("Rent (sample)", Store.LoadBank()[1].Description);
    }

    [Fact]
    public void An_edited_bank_amount_is_shown_side_by_side_and_replaced_only_on_request()
    {
        Import(Preview(ThreeBank, []));
        var edited = ThreeBank.Select((b, i) => i == 2 ? b with { Cost = -54.10m } : b).ToArray(); // Cost and Amount left changed
        var plan = PlanFor(Preview(edited, []));
        var row = Assert.Single(plan.Bank, r => r.Kind == MatchKind.PossibleChange);
        Assert.Equal(Store.LoadBank()[2].Id, row.Existing!.Id);
        Assert.Contains("Cost", row.Reason);
        Assert.Equal(0, plan.BankSummary.New);

        row.Decision = RowDecision.UpdateExisting;
        var batch = Store.ApplyImport(plan, T2);
        Assert.Equal(-54.10m, Store.LoadBank()[2].Cost);
        Assert.Equal(row.Existing.Id, Store.LoadBank()[2].Id); // stable id
        Store.Rollback(batch.Id, T2);
        Assert.Equal(-45.10m, Store.LoadBank()[2].Cost);
    }

    [Fact]
    public void A_category_edited_in_Excel_becomes_a_proposed_update_not_a_new_purchase()
    {
        Import(Preview([], ThreeCosts));
        var edited = ThreeCosts.Select((c, i) => i == 0 ? c with { Category = "Household", Categories2 = "Cleaning" } : c);
        var plan = PlanFor(Preview([], edited));
        var row = Assert.Single(plan.Costs, r => r.Kind == MatchKind.CategoryUpdate);
        Assert.Equal(0, plan.CostsSummary.New);
        Assert.Equal(RowDecision.UpdateExisting, row.Decision);

        var batch = Store.ApplyImport(plan, T2);
        Assert.Equal(1, batch.CostsUpdated);
        Assert.Equal(3, Store.GetCounts().CostRows);
        Assert.Equal("Household", Store.LoadCosts()[0].Category);

        Store.Rollback(batch.Id, T2);
        Assert.Equal("Groceries", Store.LoadCosts()[0].Category);
    }

    [Fact]
    public void A_category_changed_in_both_Excel_and_the_app_asks_which_one_to_keep()
    {
        Import(Preview([], ThreeCosts));
        var id = Store.LoadCosts()[0].Id;
        Store.SetCategoryOverride(id, "Food", null, T1);
        var edited = ThreeCosts.Select((c, i) => i == 0 ? c with { Category = "Household" } : c).ToArray();

        var plan = PlanFor(Preview([], edited));
        var row = Assert.Single(plan.Costs, r => r.Kind == MatchKind.CategoryConflict);
        Assert.Equal([RowDecision.KeepAppCategory, RowDecision.UseExcelCategory], row.Options);
        Assert.Equal(RowDecision.KeepAppCategory, row.Decision);
        Store.ApplyImport(plan, T2);
        var kept = Store.LoadCosts()[0];
        Assert.Equal(("Household", "Food", "Food"), (kept.Category, kept.CategoryOverride, kept.EffectiveCategory));

        // Next month the same Excel value is no longer a conflict (nothing is asked twice).
        Assert.Equal(MatchKind.PreviouslyImported, PlanFor(Preview([], edited)).Costs[0].Kind);

        // Another change in Excel: this time the user chooses the Excel value.
        var again = PlanFor(Preview([], edited.Select((c, i) => i == 0 ? c with { Category = "Home" } : c)));
        again.Costs[0].Decision = RowDecision.UseExcelCategory;
        Store.ApplyImport(again, T2);
        var used = Store.LoadCosts()[0];
        Assert.Equal(("Home", (string?)null), (used.Category, used.CategoryOverride));
    }

    [Fact]
    public void Rows_missing_from_a_newer_workbook_are_never_deleted()
    {
        Import(Preview(ThreeBank, ThreeCosts));
        var plan = PlanFor(Preview(ThreeBank[2..], ThreeCosts[..1]));
        Assert.Equal(2, plan.BankSummary.NotInWorkbook);
        Assert.Equal(2, plan.CostsSummary.NotInWorkbook);
        Store.ApplyImport(plan, T2);
        Assert.Equal((3, 3), (Store.GetCounts().BankRows, Store.GetCounts().CostRows));
    }

    [Fact]
    public void Rollback_removes_only_the_rows_of_that_import()
    {
        Import(Preview(ThreeBank[..2], []));
        var second = Import(Preview(ThreeBank, [ThreeCosts[0]]), T2);
        Assert.Equal((1, 1), (second.BankAdded, second.CostsAdded));

        var result = Store.Rollback(second.Id, T2);
        Assert.Equal(2, result.RowsRemoved);
        Assert.Equal((2, 0), (Store.GetCounts().BankRows, Store.GetCounts().CostRows));
        Assert.True(Store.ListBatches().First(b => b.Id == second.Id).IsRolledBack);
        Assert.Throws<InvalidOperationException>(() => Store.Rollback(second.Id, T2));

        // The rolled-back row is new again on the next import.
        Assert.Equal(1, PlanFor(Preview(ThreeBank, [])).BankSummary.New);
    }

    [Fact]
    public void Rollback_keeps_a_later_correction_of_the_same_row()
    {
        Import(Preview([], ThreeCosts));
        var update = PlanFor(Preview([], ThreeCosts.Select((c, i) => i == 0 ? c with { Category = "Household" } : c)));
        var batch = Store.ApplyImport(update, T2);
        Store.SetCategoryOverride(Store.LoadCosts()[0].Id, "Food", null, T2); // corrected in the app afterwards

        var result = Store.Rollback(batch.Id, T2);
        Assert.Equal(1, result.ChangesKeptBecauseChangedLater);
        Assert.Equal("Food", Store.LoadCosts()[0].CategoryOverride);
    }

    [Fact]
    public void A_plan_made_before_the_history_changed_is_refused_and_nothing_is_saved()
    {
        var stale = PlanFor(Preview(ThreeBank, []));
        Import(Preview([ThreeBank[0]], []));
        Assert.Throws<StaleImportPlanException>(() => Store.ApplyImport(stale, T2));
        Assert.Equal(1, Store.GetCounts().BankRows);
        Assert.Single(Store.ListBatches());
    }

    [Fact]
    public void The_sheet_format_is_remembered_and_confirmed_header_names_are_reused()
    {
        Import(Preview(ThreeBank, ThreeCosts));
        var format = Store.GetRememberedFormat(DatasetKind.Bank);
        Assert.NotNull(format);
        Assert.Equal("account overview", format.SheetName);
        Assert.True(format.SameAs(Preview(ThreeBank, ThreeCosts).Bank.Detection));

        var renamed = Build([], ThreeCosts, costsCategories2Header: "Subcategory");
        var before = ImportAnalyzer.Analyze(renamed, "x.xlsx", BankProfile.Default, T1);
        Assert.Equal(DetectionStatus.NeedsMapping, before.Costs.Detection.Status);

        Store.SaveHeaderAlias(DatasetKind.Costs, "Subcategory", Schemas.CostsColumns.Categories2, T1);
        var aliases = new HeaderAliases(Store.GetHeaderAliases(DatasetKind.Bank), Store.GetHeaderAliases(DatasetKind.Costs));
        var after = ImportAnalyzer.Analyze(renamed, "x.xlsx", BankProfile.Default, T1, aliases);
        Assert.Equal(DetectionStatus.Recognised, after.Costs.Detection.Status);
        Assert.All(HistoryMatcher.Plan(after, Store).Costs, r => Assert.Equal(MatchKind.PreviouslyImported, r.Kind));

        Assert.Throws<ArgumentException>(() => Store.SaveHeaderAlias(DatasetKind.Costs, "Category", Schemas.CostsColumns.Categories2, T1));
    }
}

public sealed class InMemoryHistoryStoreTests : HistoryStoreContractTests
{
    protected override IHistoryStore Store { get; } = new InMemoryHistoryStore();
}

public sealed class SqliteHistoryStoreTests : HistoryStoreContractTests
{
    private readonly TempDirectory _dir = new();
    private readonly Core.Storage.IUnlockedSession _session;

    public SqliteHistoryStoreTests() =>
        _session = TestSupport.NewVault(_dir).CreateAsync(TestSupport.GoodPassword).GetAwaiter().GetResult();

    protected override IHistoryStore Store => _session.History;

    public override void Dispose()
    {
        _session.Dispose();
        _dir.Dispose();
        base.Dispose();
    }
}
