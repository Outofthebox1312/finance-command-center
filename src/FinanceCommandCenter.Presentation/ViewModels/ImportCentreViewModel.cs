using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinanceCommandCenter.Core.Formatting;
using FinanceCommandCenter.Core.Import;
using FinanceCommandCenter.Presentation.Demo;

namespace FinanceCommandCenter.Presentation.ViewModels;

/// <summary>A workbook the user picked or dropped. Its bytes stay in memory only.</summary>
public sealed record PickedFile(string Name, byte[] Content);

/// <summary>Opens a file dialog (implemented by the Windows app). Not available in the online demo.</summary>
public interface IWorkbookPicker
{
    Task<PickedFile?> PickWorkbookAsync();
}

/// <summary>
/// Import Centre (Phase 2): analyse a workbook and show the import simulation (SPEC §8).
/// Saving to the history database is Phase 3, so nothing is stored here.
/// In the online demo only generated sample workbooks can be analysed (never real files).
/// </summary>
public sealed partial class ImportCentreViewModel : SectionViewModel
{
    private readonly IWorkbookPicker? _picker;
    private readonly TimeProvider _time;

    public ImportCentreViewModel(bool isDemo, IWorkbookPicker? picker, TimeProvider? time = null) : base("Import Centre")
    {
        IsDemo = isDemo;
        _picker = isDemo ? null : picker;
        _time = time ?? TimeProvider.System;
        Samples = isDemo ? [.. SampleWorkbooks.All] : [];
    }

    public bool IsDemo { get; }
    public bool CanUseRealFiles => !IsDemo;
    public IReadOnlyList<SampleWorkbooks.Sample> Samples { get; }

    public string Intro => IsDemo
        ? "Try the import engine with made-up sample workbooks. Real files cannot be opened in the online demo."
        : "Choose your monthly workbook, or drag it onto this page. The app checks everything and shows a preview. Nothing is saved yet.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreview))]
    private ImportPreview? _preview;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ChooseFileCommand), nameof(LoadSampleCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string? _errorMessage;

    public bool HasPreview => Preview is not null;

    public ObservableCollection<SummaryLine> BankSummary { get; } = [];
    public ObservableCollection<SummaryLine> CostsSummary { get; } = [];
    public ObservableCollection<IssueLine> Issues { get; } = [];
    public ObservableCollection<BankLine> BankRows { get; } = [];
    public ObservableCollection<CostLine> CostRows { get; } = [];

    [ObservableProperty] private string _fileLine = "";
    [ObservableProperty] private string _verdict = "";
    [ObservableProperty] private bool _verdictOk;
    [ObservableProperty] private string _balanceLine = "";
    [ObservableProperty] private string _issueCountLine = "";
    [ObservableProperty] private string _rowsNote = "";

    public string NotSavedNotice { get; } =
        "This is a preview only. Saving approved rows to your history database comes in Phase 3, so nothing has been stored.";

    /// <summary>How many detail rows to list per sheet (all rows are still checked).</summary>
    public const int MaxListedRows = 200;
    public const int MaxListedIssues = 300;

    private bool CanAnalyse() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanAnalyse))]
    private async Task ChooseFileAsync()
    {
        if (_picker is null) return;
        var file = await _picker.PickWorkbookAsync();
        if (file is not null) await AnalyseAsync(file);
    }

    [RelayCommand(CanExecute = nameof(CanAnalyse))]
    private async Task LoadSampleAsync(string key)
    {
        var sample = SampleWorkbooks.All.First(s => s.Key == key);
        await AnalyseAsync(new PickedFile(sample.FileName, sample.Build()));
    }

    /// <summary>Called for a picked or dropped file. In the demo, real files are refused.</summary>
    public async Task AnalyseAsync(PickedFile file)
    {
        if (IsDemo && !SampleWorkbooks.All.Any(s => s.FileName == file.Name))
        {
            ErrorMessage = "The online demo only works with the made-up sample workbooks. Use the installed app for your own files.";
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var now = _time.GetUtcNow();
            var preview = await Task.Run(() => ImportAnalyzer.Analyze(file.Content, file.Name, BankProfile.Default, now));
            Show(preview);
        }
        catch (WorkbookReadException ex)
        {
            Clear();
            ErrorMessage = ex.Message; // safe: contains no cell data
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Clear()
    {
        Preview = null;
        BankSummary.Clear(); CostsSummary.Clear(); Issues.Clear(); BankRows.Clear(); CostRows.Clear();
    }

    private void Show(ImportPreview p)
    {
        Clear();
        Preview = p;
        FileLine = $"{p.FileName} · {DutchFormat.FileSize(p.FileSize)} · checked {p.AnalysedAt.ToLocalTime():dd-MM-yyyy HH:mm} · account profile: {p.Profile.AccountName} ({p.Profile.Currency})";

        var errors = p.Issues.Count(i => i.Severity == IssueSeverity.Error);
        var warnings = p.Issues.Count(i => i.Severity == IssueSeverity.Warning);
        VerdictOk = p.CanProceed && errors == 0 && warnings == 0;
        Verdict = !p.CanProceed
            ? "Import blocked: the workbook format needs attention (see the red items below)."
            : errors + warnings == 0
                ? "Everything checks out. This workbook is ready to import."
                : $"The format is recognised. Some rows need review: {errors} error(s), {warnings} warning(s).";

        Fill(BankSummary, p.Bank, p.Profile.Currency);
        Fill(CostsSummary, p.Costs, null);
        BalanceLine = p.Balance?.Summary ?? "";

        foreach (var i in p.Issues.Take(MaxListedIssues)) Issues.Add(IssueLine.From(i));
        IssueCountLine = p.Issues.Count switch
        {
            0 => "No findings.",
            var n when n > MaxListedIssues => $"{n} findings (first {MaxListedIssues} shown).",
            var n => $"{n} finding(s).",
        };

        var errorRows = p.Issues.Where(i => i.Severity >= IssueSeverity.Warning && i.Row is not null)
            .Select(i => (i.Dataset, i.Row!.Value)).ToHashSet();
        foreach (var r in p.BankRecords.Take(MaxListedRows))
            BankRows.Add(new BankLine(r.RowNumber, DutchFormat.Date(r.TransactionDate), DutchFormat.Date(r.ValueDate),
                DutchFormat.Money(r.InitialAmount, p.Profile.Currency), DutchFormat.Money(r.Cost, p.Profile.Currency),
                DutchFormat.Money(r.AmountLeft, p.Profile.Currency), r.Description ?? "",
                errorRows.Contains((DatasetKind.Bank, r.RowNumber)) ? "Review" : "OK", r.Cost >= 0));
        foreach (var c in p.CostRecords.Take(MaxListedRows))
            CostRows.Add(new CostLine(c.RowNumber, DutchFormat.Date(c.Date), c.Description, c.Category, c.Categories2,
                DutchFormat.Money(c.Cost, c.Currency), string.Join(", ", new[] { c.Name1, c.Name2 }.Where(n => n.Length > 0)),
                errorRows.Contains((DatasetKind.Costs, c.RowNumber)) ? "Review" : "OK"));
        RowsNote = p.BankRecords.Count > MaxListedRows || p.CostRecords.Count > MaxListedRows
            ? $"The first {MaxListedRows} valid rows of each sheet are listed; every row was checked."
            : "Rows that cannot be imported are not listed here; they appear under Findings.";
    }

    private static void Fill(ObservableCollection<SummaryLine> target, DatasetSummary s, string? currency)
    {
        target.Add(new("Sheet", s.Detection.SheetName is { } n ? $"'{n}'" : "not found"));
        target.Add(new("Recognition", s.Detection.Status switch
        {
            DetectionStatus.Recognised => s.Detection.MatchedByName ? "Recognised" : "Recognised by its columns",
            DetectionStatus.NeedsMapping => "Columns changed: needs confirmation",
            DetectionStatus.Ambiguous => "Ambiguous",
            _ => "Not found",
        }));
        if (!s.Detection.IsUsable) return;
        target.Add(new("Incoming records", s.IncomingRows.ToString()));
        target.Add(new("Readable records", s.ValidRows.ToString()));
        target.Add(new("Records with warnings", s.RowsWithWarnings.ToString()));
        target.Add(new("Possible duplicates in this file", s.PossibleDuplicateRows.ToString()));
        target.Add(new("Invalid records (cannot be imported)", s.InvalidRows.ToString()));
        target.Add(new("Date range", s.From is { } f && s.To is { } t ? $"{DutchFormat.Date(f)} to {DutchFormat.Date(t)}" : "-"));
        if (currency is not null) target.Add(new("Currency (from account profile)", currency));
        target.Add(new("New / previously imported", "Compared with your history in Phase 3"));
    }
}

public sealed record SummaryLine(string Label, string Value);

public sealed record IssueLine(string Severity, string Where, string Message, bool IsError, bool IsWarning)
{
    public static IssueLine From(ImportIssue i)
    {
        var where = string.Join(" · ", new[]
        {
            i.Dataset switch { DatasetKind.Bank => "Account overview", DatasetKind.Costs => "Costs", _ => "Workbook" },
            i.Row is { } r ? $"row {r}" : null,
            i.Column,
        }.Where(x => !string.IsNullOrEmpty(x)));
        return new(i.Severity switch { IssueSeverity.Error => "Error", IssueSeverity.Warning => "Check", _ => "Info" },
            where, i.Message, i.Severity == IssueSeverity.Error, i.Severity == IssueSeverity.Warning);
    }
}

public sealed record BankLine(int Row, string Date, string ValueDate, string Before, string Cost, string After, string Description, string Status, bool IsIncoming);

public sealed record CostLine(int Row, string Date, string Description, string Category, string Subcategory, string Cost, string People, string Status);
