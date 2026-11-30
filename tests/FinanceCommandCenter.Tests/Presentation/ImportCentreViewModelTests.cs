using FinanceCommandCenter.Presentation.Demo;
using FinanceCommandCenter.Presentation.ViewModels;

namespace FinanceCommandCenter.Tests.Presentation;

public class ImportCentreViewModelTests
{
    private sealed class FakePicker(PickedFile? file) : IWorkbookPicker
    {
        public int Calls;
        public Task<PickedFile?> PickWorkbookAsync() { Calls++; return Task.FromResult(file); }
    }

    [Fact]
    public async Task Clean_sample_shows_ready_verdict_and_rows()
    {
        var vm = new ImportCentreViewModel(isDemo: true, picker: null);
        await vm.LoadSampleCommand.ExecuteAsync("clean");
        Assert.True(vm.HasPreview);
        Assert.True(vm.VerdictOk);
        Assert.StartsWith("Everything checks out", vm.Verdict);
        Assert.NotEmpty(vm.BankRows);
        Assert.NotEmpty(vm.CostRows);
        Assert.Contains(vm.BankSummary, l => l.Label == "Incoming records");
        Assert.Contains(vm.BankRows, r => r.Cost.StartsWith("€ ") && r.Cost.Contains(','));
        Assert.False(vm.HasHistoryStore); // without a store it is a preview only
        Assert.False(vm.HasPlan);
    }

    [Fact]
    public async Task Changed_headers_sample_is_blocked()
    {
        var vm = new ImportCentreViewModel(isDemo: true, picker: null);
        await vm.LoadSampleCommand.ExecuteAsync("needs-mapping");
        Assert.False(vm.VerdictOk);
        Assert.StartsWith("Import blocked", vm.Verdict);
        Assert.Contains(vm.Issues, i => i.IsError && i.Message.Contains("Categories 2"));
    }

    [Fact]
    public async Task Demo_refuses_real_files_and_has_no_file_dialog()
    {
        var picker = new FakePicker(new PickedFile("my-real-finances.xlsx", SampleWorkbooks.Clean()));
        var vm = new ImportCentreViewModel(isDemo: true, picker: picker);
        Assert.False(vm.CanUseRealFiles);
        await vm.ChooseFileCommand.ExecuteAsync(null);
        Assert.Equal(0, picker.Calls);

        await vm.AnalyseAsync(new PickedFile("my-real-finances.xlsx", SampleWorkbooks.Clean()));
        Assert.False(vm.HasPreview);
        Assert.Contains("only works with the made-up sample", vm.ErrorMessage);
        Assert.DoesNotContain(vm.Samples, s => s.FileName == "my-real-finances.xlsx");
    }

    [Fact]
    public async Task Desktop_analyses_a_picked_file()
    {
        var picker = new FakePicker(new PickedFile("2026-11.xlsx", SampleWorkbooks.WithProblems()));
        var vm = new ImportCentreViewModel(isDemo: false, picker: picker);
        Assert.True(vm.CanUseRealFiles);
        Assert.Empty(vm.Samples);
        await vm.ChooseFileCommand.ExecuteAsync(null);
        Assert.Equal(1, picker.Calls);
        Assert.True(vm.HasPreview);
        Assert.Contains("2026-11.xlsx", vm.FileLine);
        Assert.Contains(vm.Issues, i => i.IsError);
        Assert.Contains(vm.BankRows, r => r.Status == "Review");
    }

    [Fact]
    public async Task Unreadable_file_shows_a_plain_error()
    {
        var vm = new ImportCentreViewModel(isDemo: false, picker: new FakePicker(new PickedFile("x.xlsx", [1, 2, 3])));
        await vm.ChooseFileCommand.ExecuteAsync(null);
        Assert.False(vm.HasPreview);
        Assert.Contains("could not be opened", vm.ErrorMessage);
    }

    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Monthly_flow_first_import_then_next_month_then_rollback()
    {
        var store = new InMemoryHistoryStore();
        var vm = new ImportCentreViewModel(isDemo: true, picker: null, store);
        var changed = 0;
        vm.HistoryChanged += (_, _) => changed++;
        Assert.Contains("history is empty", vm.HistoryLine);

        // First import: everything is new.
        await vm.LoadSampleCommand.ExecuteAsync("clean");
        Assert.True(vm.HasPlan);
        Assert.False(vm.HasReviewItems);
        Assert.StartsWith("Ready to import", vm.Verdict);
        Assert.Contains(vm.BankSummary, l => l.Label == "New records" && l.Value == "39");
        Assert.Contains("first import", vm.FormatLine);
        Assert.All(vm.BankRows, r => Assert.Equal("New", r.Status));
        Assert.StartsWith("Approve import: add 71", vm.ApproveLabel);
        vm.ApproveCommand.Execute(null);
        Assert.Equal(1, changed);
        Assert.Contains("Import #1 saved", vm.SuccessMessage);
        Assert.False(vm.HasPreview);
        Assert.Equal((39, 32), (store.GetCounts().BankRows, store.GetCounts().CostRows));
        var first = Assert.Single(vm.Batches);
        Assert.True(first.CanRollBack);

        // Next month: history rows are known, November is new, two edits need review.
        await vm.LoadSampleCommand.ExecuteAsync("next-month");
        Assert.Contains("same layout as your last import", vm.FormatLine);
        Assert.Contains(vm.BankSummary, l => l.Label == "New records" && l.Value == "13");
        Assert.Contains(vm.BankSummary, l => l.Label == "Previously imported" && l.Value == "38");
        Assert.Contains(vm.BankSummary, l => l.Label == "Potential historical changes" && l.Value == "1");
        Assert.Contains(vm.CostsSummary, l => l.Label == "New records" && l.Value == "3");
        Assert.Equal(2, vm.ReviewItems.Count);
        var category = vm.ReviewItems.Single(r => r.Kind == Core.History.MatchKind.CategoryUpdate);
        Assert.Contains("Household", category.Incoming);
        Assert.Equal(Core.History.RowDecision.UpdateExisting, category.Selected.Value);
        var description = vm.ReviewItems.Single(r => r.Kind == Core.History.MatchKind.PossibleChange);
        Assert.Equal(Core.History.RowDecision.KeepExisting, description.Selected.Value);
        description.Selected = description.Options.Single(o => o.Value == Core.History.RowDecision.UpdateExisting);
        Assert.Equal("Approve import: add 16, update 2", vm.ApproveLabel);
        vm.ApproveCommand.Execute(null);
        Assert.Equal((52, 35), (store.GetCounts().BankRows, store.GetCounts().CostRows));
        Assert.Contains(store.LoadBank(), r => r.Description!.EndsWith("receipt checked"));

        // Same workbook again: nothing new.
        await vm.LoadSampleCommand.ExecuteAsync("next-month");
        Assert.StartsWith("Nothing new", vm.Verdict);
        Assert.True(vm.VerdictOk);

        // Roll back the second import (asks first).
        var second = vm.Batches.First(b => b.Id == 2);
        vm.AskRollbackCommand.Execute(second);
        Assert.True(vm.HasPendingRollback);
        Assert.Contains("#2", vm.PendingRollbackText);
        vm.ConfirmRollbackCommand.Execute(null);
        Assert.Contains("16 row(s) removed, 2 change(s) reversed", vm.SuccessMessage);
        Assert.Equal((39, 32), (store.GetCounts().BankRows, store.GetCounts().CostRows));
        Assert.Contains(vm.Batches, b => b.Id == 2 && !b.CanRollBack);
        Assert.DoesNotContain(store.LoadBank(), r => r.Description!.EndsWith("receipt checked"));
    }

    [Fact]
    public async Task Changed_headers_can_be_confirmed_once_and_are_remembered()
    {
        var store = new InMemoryHistoryStore();
        var vm = new ImportCentreViewModel(isDemo: true, picker: null, store);
        await vm.LoadSampleCommand.ExecuteAsync("needs-mapping");
        Assert.True(vm.NeedsMapping);
        var choice = Assert.Single(vm.MappingChoices);
        Assert.Equal("Categories 2", choice.ExpectedHeader);
        Assert.Contains("Subcategory", choice.Candidates);

        await vm.ConfirmMappingCommand.ExecuteAsync(null); // nothing chosen yet
        Assert.Contains("Choose a column", vm.ErrorMessage);

        choice.Selected = "Subcategory";
        await vm.ConfirmMappingCommand.ExecuteAsync(null);
        Assert.False(vm.NeedsMapping);
        Assert.True(vm.HasPlan);
        Assert.StartsWith("Ready to import", vm.Verdict);

        // A new Import Centre (e.g. after unlocking again) recognises it straight away.
        var later = new ImportCentreViewModel(isDemo: true, picker: null, store);
        await later.LoadSampleCommand.ExecuteAsync("needs-mapping");
        Assert.False(later.NeedsMapping);
        Assert.True(later.HasPlan);
    }

    [Fact]
    public async Task History_sections_refresh_after_an_import()
    {
        using var dir = new TempDirectory();
        using var session = await TestSupport.NewVault(dir).CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken);
        var import = new ImportCentreViewModel(isDemo: false, picker: new FakePicker(new PickedFile("2026-10.xlsx", SampleWorkbooks.Clean())), session.History);
        var shell = new ShellViewModel(session, () => { }, import);
        var bank = Assert.IsType<AccountOverviewViewModel>(shell.Sections.Single(s => s.Title == "Account Overview"));
        var costs = Assert.IsType<HistorySectionViewModel>(shell.Sections.Single(s => s.Title == "Costs"));
        Assert.False(bank.HasRows);

        await import.ChooseFileCommand.ExecuteAsync(null);
        import.ApproveCommand.Execute(null);
        Assert.True(bank.HasRows);
        Assert.Equal(39, bank.Rows.Count);
        Assert.True(DateOnly.ParseExact(bank.Rows[0].Date, "dd-MM-yyyy") >= DateOnly.ParseExact(bank.Rows[^1].Date, "dd-MM-yyyy"));
        Assert.NotEqual("-", bank.Accounts[0].Balance);
        Assert.Equal(32, costs.CostRows.Count);
        Assert.Contains("32 purchase(s)", costs.CountLine);
    }

    [Fact]
    public async Task Shell_uses_the_real_import_centre()
    {
        using var dir = new TempDirectory();
        using var session = await TestSupport.NewVault(dir).CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken);
        var shell = new ShellViewModel(session, () => { });
        Assert.IsType<ImportCentreViewModel>(shell.Sections.Single(s => s.Title == "Import Centre"));
    }
}
