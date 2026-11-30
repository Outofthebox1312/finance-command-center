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
        Assert.Contains("Phase 3", vm.NotSavedNotice);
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

    [Fact]
    public async Task Shell_uses_the_real_import_centre()
    {
        using var dir = new TempDirectory();
        using var session = await TestSupport.NewVault(dir).CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken);
        var shell = new ShellViewModel(session, () => { });
        Assert.IsType<ImportCentreViewModel>(shell.Sections.Single(s => s.Title == "Import Centre"));
    }
}
