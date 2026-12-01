using FinanceCommandCenter.Presentation.Demo;
using FinanceCommandCenter.Presentation.ViewModels;

namespace FinanceCommandCenter.Tests.Presentation;

public class CostsSectionViewModelTests
{
    private static async Task<(InMemoryHistoryStore Store, CostsSectionViewModel Vm)> Setup()
    {
        var store = new InMemoryHistoryStore();
        var import = new ImportCentreViewModel(isDemo: true, picker: null, store);
        await import.LoadSampleCommand.ExecuteAsync("clean");
        import.ApproveCommand.Execute(null);
        return (store, new CostsSectionViewModel(store));
    }

    [Fact]
    public async Task Lists_purchases_newest_first_with_filters_and_totals()
    {
        var (_, vm) = await Setup();
        Assert.Equal(46, vm.Rows.Count);
        Assert.Contains("Total: € ", vm.CountLine);
        Assert.All(vm.Rows, r => Assert.Equal("Excel", r.Status));
        Assert.True(DateOnly.ParseExact(vm.Rows[0].Date, "dd-MM-yyyy") >= DateOnly.ParseExact(vm.Rows[^1].Date, "dd-MM-yyyy"));

        var category = vm.CategoryFilterOptions[1];
        vm.CategoryFilter = category;
        Assert.NotEmpty(vm.Rows);
        Assert.All(vm.Rows, r => Assert.Equal(category, r.Category));
        vm.CategoryFilter = vm.CategoryFilterOptions[0];

        var person = vm.PersonFilterOptions[1];
        vm.PersonFilter = person;
        Assert.All(vm.Rows, r => Assert.Contains(person, r.People));
        vm.PersonFilter = vm.PersonFilterOptions[0];

        vm.SearchText = "zzz-nothing";
        Assert.False(vm.HasRows);
        Assert.Equal("No purchases match the filter.", vm.CountLine);
    }

    [Fact]
    public async Task Bulk_edit_changes_the_category_of_the_selected_purchases_only()
    {
        var (store, vm) = await Setup();
        vm.Rows[0].IsSelected = true;
        vm.Rows[1].IsSelected = true;
        Assert.Equal("2 purchase(s) selected", vm.SelectionLine);
        var changed = 0;
        vm.HistoryChanged += (_, _) => changed++;
        vm.BulkCategory = "Gifts";
        vm.BulkCategories2 = "Birthdays";
        vm.ApplyBulkCategoryCommand.Execute(null);
        Assert.Null(vm.ErrorMessage);
        Assert.Equal(2, store.LoadCosts().Count(c => c.HasOverride && c.EffectiveCategory == "Gifts"));
        Assert.Equal(1, changed);
        Assert.Equal(2, vm.Rows.Count(r => r.Status == "Corrected"));
        Assert.Equal(2, vm.SelectedCount); // selection survives the refresh

        vm.BulkTag = "Presents";
        vm.AddTagToSelectedCommand.Execute(null);
        vm.TagFilter = "Presents";
        Assert.Equal(2, vm.Rows.Count);

        vm.ResetSelectedCategoriesCommand.Execute(null);
        Assert.DoesNotContain(store.LoadCosts(), c => c.HasOverride);
        vm.SelectAllShownCommand.Execute(null);
        vm.ClearSelectionCommand.Execute(null);
        Assert.False(vm.HasSelection);
    }

    [Fact]
    public async Task Empty_bulk_category_shows_a_message()
    {
        var (_, vm) = await Setup();
        vm.Rows[0].IsSelected = true;
        vm.ApplyBulkCategoryCommand.Execute(null);
        Assert.Contains("category", vm.ErrorMessage);
    }

    [Fact]
    public async Task Opening_a_purchase_and_splitting_it()
    {
        var (store, vm) = await Setup();
        var row = vm.Rows.First(r => r.Record.Cost > 10m);
        vm.OpenPurchaseCommand.Execute(row);
        Assert.True(vm.HasOpenRow);
        Assert.Contains("From Excel:", vm.OpenExcelLine);

        vm.StartSplitCommand.Execute(null);
        Assert.Equal(2, vm.SplitParts.Count);
        Assert.False(vm.SplitAddsUp);          // the second part has no amount yet
        Assert.StartsWith("Type an amount for every part", vm.SplitRemainder);
        vm.SplitParts[1].Amount = "0";
        vm.SplitParts[0].Amount = "5,00";
        Assert.False(vm.SplitAddsUp);
        Assert.StartsWith("Still to divide: € ", vm.SplitRemainder);
        vm.SplitParts[1].Amount = Core.Formatting.DutchFormat.Money(row.Record.Cost - 5m).Replace("€ ", "");
        vm.SplitParts[1].Category = "Household";
        Assert.True(vm.SplitAddsUp);
        vm.SaveSplitCommand.Execute(null);
        Assert.Null(vm.OpenError);
        Assert.Equal(2, store.LoadSplits()[row.Id].Count);
        Assert.Equal("Split", vm.Rows.Single(r => r.Id == row.Id).Status);

        vm.CategoryFilter = "Household";       // a split part counts for its category
        Assert.Contains(vm.Rows, r => r.Id == row.Id);
        vm.RemoveSplitCommand.Execute(null);
        Assert.Empty(store.LoadSplits());
    }

    [Fact]
    public async Task A_split_that_does_not_add_up_is_refused_with_the_difference()
    {
        var (_, vm) = await Setup();
        vm.OpenPurchaseCommand.Execute(vm.Rows.First(r => r.Record.Cost > 10m));
        vm.StartSplitCommand.Execute(null);
        vm.SplitParts[1].Amount = "1,00";
        vm.SplitParts[1].Category = "Household";
        vm.SaveSplitCommand.Execute(null);
        Assert.Contains("difference", vm.OpenError);
    }

    [Fact]
    public async Task Correcting_one_purchase_and_tags_on_the_open_purchase()
    {
        var (store, vm) = await Setup();
        var row = vm.Rows[3];
        vm.OpenPurchaseCommand.Execute(row);
        vm.EditCategory = "Travel";
        vm.EditCategories2 = "";
        vm.SaveCategoryCommand.Execute(null);
        Assert.Equal("Travel", store.LoadCosts().Single(c => c.Id == row.Id).EffectiveCategory);
        Assert.Contains("Your correction: Travel", vm.OpenExcelLine);

        vm.NewTag = "Trip";
        vm.AddTagToOpenCommand.Execute(null);
        Assert.Equal(["Trip"], vm.OpenTags);
        vm.RemoveTagFromOpenCommand.Execute("Trip");
        Assert.Empty(vm.OpenTags);

        vm.UseExcelCategoryCommand.Execute(null);
        Assert.False(store.LoadCosts().Single(c => c.Id == row.Id).HasOverride);
        Assert.Equal(row.Record.Category, vm.EditCategory);
    }

    [Fact]
    public async Task Categories_and_merchant_rules_can_be_created()
    {
        var (_, vm) = await Setup();
        vm.NewCategory = "Gifts";
        vm.CreateCategoryCommand.Execute(null);
        Assert.Contains(vm.Categories, c => c.Category == "Gifts" && c.Source == "Created in the app");
        Assert.Contains("Gifts", vm.CategoryNames);
        Assert.Equal("", vm.NewCategory);

        var description = vm.Rows[0].Description;
        vm.NewPattern = description[..Math.Min(6, description.Length)];
        vm.NewMerchant = "Corner Shop";
        vm.AddMerchantRuleCommand.Execute(null);
        Assert.Equal("Corner Shop", vm.Rows[0].Merchant);
        vm.SearchText = "corner shop";
        Assert.NotEmpty(vm.Rows);
        vm.RemoveMerchantRuleCommand.Execute(vm.MerchantRules[0]);
        Assert.False(vm.HasMerchantRules);
    }
}
