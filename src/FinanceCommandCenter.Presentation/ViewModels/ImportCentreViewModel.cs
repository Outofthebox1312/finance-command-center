using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinanceCommandCenter.Core.Accounts;
using FinanceCommandCenter.Core.Formatting;
using FinanceCommandCenter.Core.History;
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
/// Import Centre (Phases 2–3): analyse a workbook, compare it with the history database, let the user
/// review and approve, save atomically, and list past imports with rollback (SPEC §3, §8).
/// In the online demo only generated sample workbooks can be used (never real files).
/// </summary>
public sealed partial class ImportCentreViewModel : SectionViewModel
{
    private readonly IWorkbookPicker? _picker;
    private readonly TimeProvider _time;
    private readonly IHistoryStore? _history;
    private PickedFile? _lastFile;

    public ImportCentreViewModel(bool isDemo, IWorkbookPicker? picker, IHistoryStore? history = null, TimeProvider? time = null) : base("Import Centre")
    {
        IsDemo = isDemo;
        _picker = isDemo ? null : picker;
        _history = history;
        _time = time ?? TimeProvider.System;
        Samples = isDemo ? [.. SampleWorkbooks.All] : [];
        RefreshAccounts();
        RefreshHistory();
    }

    /// <summary>The account the bank sheet belongs to (SPEC §15: independent import profiles).</summary>
    public ObservableCollection<AccountProfile> Accounts { get; } = [];
    public bool HasSeveralAccounts => Accounts.Count > 1;

    [ObservableProperty]
    private AccountProfile? _selectedAccount;

    partial void OnSelectedAccountChanged(AccountProfile? oldValue, AccountProfile? newValue)
    {
        // Check the same workbook again for the newly chosen account.
        if (oldValue is not null && newValue is not null && oldValue.Id != newValue.Id && _lastFile is not null && !IsBusy)
            _ = AnalyseAsync(_lastFile);
    }

    /// <summary>Reloads the account list (after accounts were edited), keeping the choice where possible.</summary>
    public void RefreshAccounts()
    {
        var keep = SelectedAccount?.Id;
        var list = _history?.ListAccounts() ?? [AccountRules.DefaultProfile()];
        Accounts.Clear();
        foreach (var a in list) Accounts.Add(a);
        // Set the field directly: refreshing the list must not trigger a new analysis.
#pragma warning disable MVVMTK0034 // set the field on purpose: a refreshed list must not trigger the change handler
        _selectedAccount = Accounts.FirstOrDefault(a => a.Id == keep) ?? Accounts.FirstOrDefault(a => a.IsDefault) ?? Accounts.FirstOrDefault();
#pragma warning restore MVVMTK0034
        OnPropertyChanged(nameof(SelectedAccount));
        OnPropertyChanged(nameof(HasSeveralAccounts));
    }

    /// <summary>Raised after an import or rollback changed the history, so other sections can refresh.</summary>
    public event EventHandler? HistoryChanged;

    public bool IsDemo { get; }
    public bool CanUseRealFiles => !IsDemo;
    public bool HasHistoryStore => _history is not null;
    public IReadOnlyList<SampleWorkbooks.Sample> Samples { get; }

    public string Intro => IsDemo
        ? "Try the monthly import with made-up sample workbooks: import one, then the next month, and see what is new, already known or changed. Real files cannot be opened in the online demo."
        : "Choose your monthly workbook, or drag it onto this page. The app compares it with your history and shows what will happen. Nothing is saved until you approve.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreview))]
    private ImportPreview? _preview;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlan))]
    [NotifyCanExecuteChangedFor(nameof(ApproveCommand))]
    private ImportPlan? _plan;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ChooseFileCommand), nameof(LoadSampleCommand), nameof(ApproveCommand), nameof(ConfirmMappingCommand))]
    private bool _isBusy;

    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string? _successMessage;

    public bool HasPreview => Preview is not null;
    public bool HasPlan => Plan is not null;

    public ObservableCollection<SummaryLine> BankSummary { get; } = [];
    public ObservableCollection<SummaryLine> CostsSummary { get; } = [];
    public ObservableCollection<IssueLine> Issues { get; } = [];
    public ObservableCollection<BankLine> BankRows { get; } = [];
    public ObservableCollection<CostLine> CostRows { get; } = [];
    public ObservableCollection<ReviewItemViewModel> ReviewItems { get; } = [];
    public ObservableCollection<MappingChoiceViewModel> MappingChoices { get; } = [];
    public ObservableCollection<BatchLine> Batches { get; } = [];

    [ObservableProperty] private string _fileLine = "";
    [ObservableProperty] private string _verdict = "";
    [ObservableProperty] private bool _verdictOk;
    [ObservableProperty] private string _balanceLine = "";
    [ObservableProperty] private string _issueCountLine = "";
    [ObservableProperty] private string _rowsNote = "";
    [ObservableProperty] private string _formatLine = "";
    [ObservableProperty] private string _reviewNote = "";
    [ObservableProperty] private string _approveLabel = "Approve import";
    [ObservableProperty] private string _historyLine = "";
    [ObservableProperty] private bool _needsMapping;
    [ObservableProperty] private bool _hasReviewItems;
    [ObservableProperty] private bool _hasBatches;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingRollback), nameof(PendingRollbackText))]
    private BatchLine? _pendingRollback;

    public bool HasPendingRollback => PendingRollback is not null;
    public string PendingRollbackText => PendingRollback is { } b
        ? $"Roll back import #{b.Id} ({b.FileName})? Rows it added are removed from your history and changes it made are reversed. Other imports and later corrections are not touched."
        : "";

    public string NoStoreNotice { get; } = "This is a preview only: no history database is open, so nothing can be saved.";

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
        SuccessMessage = null;
        PendingRollback = null;
        try
        {
            var now = _time.GetUtcNow();
            var profile = (SelectedAccount ?? AccountRules.DefaultProfile()).ToBankProfile();
            var aliases = _history is null
                ? HeaderAliases.None
                : new HeaderAliases(_history.GetHeaderAliases(DatasetKind.Bank), _history.GetHeaderAliases(DatasetKind.Costs));
            var preview = await Task.Run(() => ImportAnalyzer.Analyze(file.Content, file.Name, profile, now, aliases));
            var plan = _history is not null && preview.CanProceed ? HistoryMatcher.Plan(preview, _history) : null;
            _lastFile = file;
            Show(preview, plan);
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

    private bool CanApprove() => !IsBusy && Plan is not null && _history is not null;

    /// <summary>Saves the approved plan in one transaction and records the batch.</summary>
    [RelayCommand(CanExecute = nameof(CanApprove))]
    private void Approve()
    {
        if (Plan is null || _history is null) return;
        try
        {
            var batch = _history.ApplyImport(Plan, _time.GetUtcNow());
            Clear();
            SuccessMessage = $"Import #{batch.Id} saved: {batch.BankAdded} bank transaction(s) and {batch.CostsAdded} purchase(s) added, " +
                             $"{batch.BankUpdated + batch.CostsUpdated} record(s) updated. You can roll it back below.";
            RefreshHistory();
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (StaleImportPlanException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (AccountRuleException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    private void AskRollback(BatchLine batch) => PendingRollback = batch;

    [RelayCommand]
    private void CancelRollback() => PendingRollback = null;

    [RelayCommand]
    private void ConfirmRollback()
    {
        if (PendingRollback is not { } b || _history is null) return;
        var r = _history.Rollback(b.Id, _time.GetUtcNow());
        PendingRollback = null;
        Clear();
        SuccessMessage = $"Import #{r.BatchId} rolled back: {r.RowsRemoved} row(s) removed, {r.ChangesReverted} change(s) reversed" +
                         (r.ChangesKeptBecauseChangedLater > 0 ? $", {r.ChangesKeptBecauseChangedLater} kept because they were changed again later." : ".");
        RefreshHistory();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    private bool CanConfirmMapping() => !IsBusy && _history is not null;

    /// <summary>Remembers the chosen header names for the missing columns and checks the workbook again.</summary>
    [RelayCommand(CanExecute = nameof(CanConfirmMapping))]
    private async Task ConfirmMappingAsync()
    {
        if (_history is null || _lastFile is null) return;
        var chosen = MappingChoices.Where(m => !string.IsNullOrEmpty(m.Selected)).ToList();
        if (chosen.Count == 0 || chosen.Count != MappingChoices.Count)
        {
            ErrorMessage = "Choose a column from your workbook for every missing column first.";
            return;
        }
        if (chosen.Where(m => m.Kind == DatasetKind.Costs).GroupBy(m => m.Selected).Any(g => g.Count() > 1) ||
            chosen.Where(m => m.Kind == DatasetKind.Bank).GroupBy(m => m.Selected).Any(g => g.Count() > 1))
        {
            ErrorMessage = "Each workbook column can only be used once.";
            return;
        }
        var now = _time.GetUtcNow();
        foreach (var m in chosen) _history.SaveHeaderAlias(m.Kind, m.Selected!, m.ColumnKey, now);
        await AnalyseAsync(_lastFile);
    }

    private void RefreshHistory()
    {
        Batches.Clear();
        if (_history is null) { HistoryLine = ""; HasBatches = false; return; }
        foreach (var b in _history.ListBatches()) Batches.Add(BatchLine.From(b));
        HasBatches = Batches.Count > 0;
        var c = _history.GetCounts();
        HistoryLine = c.BankRows + c.CostRows == 0
            ? "Your history is empty. Your first import creates it."
            : $"Your history: {c.BankRows} bank transaction(s) and {c.CostRows} purchase(s) from {c.Batches} import(s).";
    }

    private void Clear()
    {
        Preview = null;
        Plan = null;
        BankSummary.Clear(); CostsSummary.Clear(); Issues.Clear(); BankRows.Clear(); CostRows.Clear();
        ReviewItems.Clear(); MappingChoices.Clear();
        NeedsMapping = false;
        HasReviewItems = false;
    }

    private void Show(ImportPreview p, ImportPlan? plan)
    {
        Clear();
        Preview = p;
        Plan = plan;
        FileLine = $"{p.FileName} · {DutchFormat.FileSize(p.FileSize)} · checked {p.AnalysedAt.ToLocalTime():dd-MM-yyyy HH:mm} · bank sheet goes to: {p.Profile.Label} ({p.Profile.Currency})";

        var errors = p.Issues.Count(i => i.Severity == IssueSeverity.Error);
        var warnings = p.Issues.Count(i => i.Severity == IssueSeverity.Warning);
        VerdictOk = p.CanProceed && errors == 0 && warnings == 0 && (plan is null || !plan.ReviewRows.Any());
        Verdict = !p.CanProceed
            ? "Import blocked: the workbook format needs attention (see below)."
            : plan is null
                ? (errors + warnings == 0 ? "Everything checks out." : $"The format is recognised. Some rows need attention: {errors} error(s), {warnings} warning(s).")
                : !plan.HasChanges
                    ? "Nothing new: everything in this workbook is already in your history."
                    : $"Ready to import: {plan.RowsToAdd} record(s) to add, {plan.RowsToUpdate} to update." +
                      (plan.ReviewRows.Any() ? $" {plan.ReviewRows.Count()} need your review." : "") +
                      (errors + warnings > 0 ? $" Findings: {errors} error(s), {warnings} warning(s)." : "");

        FormatLine = _history is null ? "" : string.Join(" ", new[] { p.Bank.Detection, p.Costs.Detection }
            .Where(d => d.IsUsable)
            .Select(d => _history.GetRememberedFormat(d.Kind) switch
            {
                null => $"{Name(d.Kind)}: first import of this sheet; its layout will be remembered.",
                var f when f.SameAs(d) => $"{Name(d.Kind)}: same layout as your last import.",
                _ => $"{Name(d.Kind)}: recognised, but the sheet name or column order differs from your last import.",
            }));

        Fill(BankSummary, p.Bank, plan?.BankSummary, p.Profile.Currency);
        Fill(CostsSummary, p.Costs, plan?.CostsSummary, null);
        BalanceLine = p.Balance?.Summary ?? "";

        foreach (var i in p.Issues.Take(MaxListedIssues)) Issues.Add(IssueLine.From(i));
        IssueCountLine = p.Issues.Count switch
        {
            0 => "No findings.",
            var n when n > MaxListedIssues => $"{n} findings (first {MaxListedIssues} shown).",
            var n => $"{n} finding(s).",
        };

        // Column mapping confirmation (changed headers).
        foreach (var d in new[] { p.Bank.Detection, p.Costs.Detection }.Where(d => d.Status == DetectionStatus.NeedsMapping && d.ExtraHeaders.Count > 0))
        {
            var schema = d.Kind == DatasetKind.Bank ? Schemas.Bank : Schemas.Costs;
            foreach (var missing in d.MissingRequired)
            {
                var spec = schema.Columns.First(c => c.Header == missing);
                MappingChoices.Add(new MappingChoiceViewModel(d.Kind, Name(d.Kind), spec.Key, missing, d.ExtraHeaders));
            }
        }
        NeedsMapping = MappingChoices.Count > 0 && _history is not null;

        // Review list (records that need a decision), then per-row results.
        if (plan is not null)
        {
            foreach (var r in plan.ReviewRows) ReviewItems.Add(new ReviewItemViewModel(r, p.Profile.Currency, RefreshApproveLabel));
            HasReviewItems = ReviewItems.Count > 0;
            ReviewNote = HasReviewItems
                ? "These records need your decision. A safe choice is already selected: nothing in your history is overwritten unless you choose it. Change any choice before approving."
                : "";
            RefreshApproveLabel();
        }

        var warnedRows = p.Issues.Where(i => i.Severity >= IssueSeverity.Warning && i.Row is not null).Select(i => (i.Dataset, i.Row!.Value)).ToHashSet();
        var bankResults = plan?.Bank.ToDictionary(r => r.SourceRow, r => (PlannedRow)r);
        var costResults = plan?.Costs.ToDictionary(r => r.SourceRow, r => (PlannedRow)r);
        string Status(DatasetKind kind, int row, Dictionary<int, PlannedRow>? results) =>
            results is not null && results.TryGetValue(row, out var pr) ? ResultText(pr)
            : warnedRows.Contains((kind, row)) ? "Review" : "OK";

        foreach (var r in p.BankRecords.Take(MaxListedRows))
            BankRows.Add(new BankLine(r.RowNumber, DutchFormat.Date(r.TransactionDate), DutchFormat.Date(r.ValueDate),
                DutchFormat.Money(r.InitialAmount, p.Profile.Currency), DutchFormat.Money(r.Cost, p.Profile.Currency),
                DutchFormat.Money(r.AmountLeft, p.Profile.Currency), r.Description ?? "",
                Status(DatasetKind.Bank, r.RowNumber, bankResults), r.Cost >= 0));
        foreach (var c in p.CostRecords.Take(MaxListedRows))
            CostRows.Add(new CostLine(c.RowNumber, DutchFormat.Date(c.Date), c.Description, c.Category, c.Categories2,
                DutchFormat.Money(c.Cost, c.Currency), string.Join(", ", new[] { c.Name1, c.Name2 }.Where(n => n.Length > 0)),
                Status(DatasetKind.Costs, c.RowNumber, costResults)));
        RowsNote = p.BankRecords.Count > MaxListedRows || p.CostRecords.Count > MaxListedRows
            ? $"The first {MaxListedRows} valid rows of each sheet are listed; every row was checked."
            : "Rows that cannot be imported are not listed here; they appear under Findings.";
    }

    private void RefreshApproveLabel()
    {
        if (Plan is null) return;
        ApproveLabel = Plan.HasChanges
            ? $"Approve import: add {Plan.RowsToAdd}, update {Plan.RowsToUpdate}"
            : "Approve (record this check; nothing to add)";
    }

    private static string Name(DatasetKind k) => k == DatasetKind.Bank ? "Account overview" : "Costs";

    private static string ResultText(PlannedRow r) => r.Kind switch
    {
        MatchKind.New => r.Decision == RowDecision.Add ? "New" : "New (skip)",
        MatchKind.PreviouslyImported => "Known",
        MatchKind.ExactDuplicate => r.Decision == RowDecision.Add ? "Duplicate (add)" : "Duplicate",
        MatchKind.PossibleDuplicate => "Review",
        _ => "Review",
    };

    private static void Fill(ObservableCollection<SummaryLine> target, DatasetSummary s, PlanSummary? plan, string? currency)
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
        if (plan is not null)
        {
            target.Add(new("New records", plan.New.ToString()));
            target.Add(new("Previously imported", plan.PreviouslyImported.ToString()));
            target.Add(new("Exact duplicates", plan.ExactDuplicates.ToString()));
            target.Add(new("Possible duplicates", plan.PossibleDuplicates.ToString()));
            target.Add(new("Potential historical changes", plan.PotentialChanges.ToString()));
            target.Add(new("Invalid records (cannot be imported)", plan.Invalid.ToString()));
            target.Add(new("In history but not in this file (kept)", plan.NotInWorkbook.ToString()));
        }
        else
        {
            target.Add(new("Readable records", s.ValidRows.ToString()));
            target.Add(new("Possible duplicates in this file", s.PossibleDuplicateRows.ToString()));
            target.Add(new("Invalid records (cannot be imported)", s.InvalidRows.ToString()));
        }
        target.Add(new("Records with warnings", s.RowsWithWarnings.ToString()));
        target.Add(new("Date range", s.From is { } f && s.To is { } t ? $"{DutchFormat.Date(f)} to {DutchFormat.Date(t)}" : "-"));
        if (currency is not null) target.Add(new("Currency (from the account)", currency));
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

public sealed record BatchLine(long Id, string FileName, string When, string Summary, bool CanRollBack, string State)
{
    public static BatchLine From(ImportBatchInfo b) => new(b.Id, b.FileName,
        b.ImportedUtc.ToLocalTime().ToString("dd-MM-yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture),
        $"Bank +{b.BankAdded} / {b.BankUpdated} updated · Costs +{b.CostsAdded} / {b.CostsUpdated} updated",
        !b.IsRolledBack,
        b.RolledBackUtc is { } r ? $"Rolled back {r.ToLocalTime().ToString("dd-MM-yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture)}" : "Active");
}

/// <summary>One choice the user can make for a record under review.</summary>
public sealed record DecisionOption(RowDecision Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A record that needs a decision, shown with the stored and incoming versions side by side.</summary>
public sealed partial class ReviewItemViewModel : ObservableObject
{
    private readonly PlannedRow _row;
    private readonly Action _changed;

    public ReviewItemViewModel(PlannedRow row, string currency, Action changed)
    {
        _row = row;
        _changed = changed;
        (Sheet, Incoming, Stored) = row switch
        {
            PlannedBankRow b => ("Account overview", HistoryMatcher.Describe(b.Incoming, currency), b.Existing is { } e ? HistoryMatcher.Describe(e) : "-"),
            PlannedCostRow c => ("Costs", HistoryMatcher.Describe(c.Incoming), c.Existing is { } e ? HistoryMatcher.Describe(e) : "-"),
            _ => throw new ArgumentException("Unknown row type.", nameof(row)),
        };
        Options = row.Options.Select(o => new DecisionOption(o, Label(o, row.Kind))).ToList();
        _selected = Options.First(o => o.Value == row.Decision);
    }

    public string Sheet { get; }
    public string Title => $"{Sheet} · row {_row.SourceRow} · {KindText(_row.Kind)}";
    public string Reason => _row.Reason;
    public string Stored { get; }
    public string Incoming { get; }
    public IReadOnlyList<DecisionOption> Options { get; }
    public MatchKind Kind => _row.Kind;

    [ObservableProperty]
    private DecisionOption _selected;

    partial void OnSelectedChanged(DecisionOption value)
    {
        if (value is null) return;
        _row.Decision = value.Value;
        _changed();
    }

    private static string KindText(MatchKind k) => k switch
    {
        MatchKind.ExactDuplicate => "exact duplicate",
        MatchKind.PossibleDuplicate => "possible duplicate",
        MatchKind.DescriptionFill => "description to fill in",
        MatchKind.PossibleChange => "possible change",
        MatchKind.CategoryUpdate => "category changed in Excel",
        MatchKind.CategoryConflict => "category conflict",
        _ => k.ToString(),
    };

    private static string Label(RowDecision d, MatchKind k) => d switch
    {
        RowDecision.Add => k == MatchKind.PossibleChange ? "Add it as a separate new record" : "Add it",
        RowDecision.Skip => "Skip it (do not import)",
        RowDecision.KeepExisting => "Keep the stored version (ignore this row)",
        RowDecision.UpdateExisting => k switch
        {
            MatchKind.DescriptionFill => "Fill in the description",
            MatchKind.CategoryUpdate => "Update the category",
            _ => "Replace the stored version with this row",
        },
        RowDecision.KeepAppCategory => "Keep my correction in the app",
        RowDecision.UseExcelCategory => "Use the category from Excel",
        _ => d.ToString(),
    };
}

/// <summary>A required column that was not found: the user picks which workbook column holds it.</summary>
public sealed partial class MappingChoiceViewModel(DatasetKind kind, string sheet, string columnKey, string expectedHeader, IReadOnlyList<string> candidates)
    : ObservableObject
{
    public DatasetKind Kind { get; } = kind;
    public string Sheet { get; } = sheet;
    public string ColumnKey { get; } = columnKey;
    public string ExpectedHeader { get; } = expectedHeader;
    public IReadOnlyList<string> Candidates { get; } = candidates;
    public string Prompt => $"{Sheet}: which column holds '{ExpectedHeader}'?";

    [ObservableProperty] private string? _selected;
}
