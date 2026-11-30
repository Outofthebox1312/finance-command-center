using FinanceCommandCenter.Core.Import;

namespace FinanceCommandCenter.Core.History;

/// <summary>How an incoming row relates to the history (SPEC §3, §6, §7, §8). FORMULAS.md §E.</summary>
public enum MatchKind
{
    /// <summary>Not in the history: will be added.</summary>
    New,
    /// <summary>Already in the history (matched one-to-one): skipped.</summary>
    PreviouslyImported,
    /// <summary>Bank: an extra identical copy (same dates and balances) beyond what history holds. Skipped unless you choose otherwise.</summary>
    ExactDuplicate,
    /// <summary>Costs: one more identical purchase than history holds. Added (occurrence-aware) but shown for review.</summary>
    PossibleDuplicate,
    /// <summary>Bank: same transaction; history has no description and the workbook has one (D12). Proposed fill-in.</summary>
    DescriptionFill,
    /// <summary>Looks like an edited version of a stored record. Shown side by side; nothing changes unless you choose.</summary>
    PossibleChange,
    /// <summary>Costs: same purchase, Category / Categories 2 edited in Excel (D10). Proposed category update.</summary>
    CategoryUpdate,
    /// <summary>Costs: category edited in Excel AND corrected in the app (D19). You choose which one to keep.</summary>
    CategoryConflict,
}

/// <summary>What happens to one incoming row when the plan is approved.</summary>
public enum RowDecision
{
    /// <summary>Add the incoming row as a new record.</summary>
    Add,
    /// <summary>Do not import the incoming row.</summary>
    Skip,
    /// <summary>Update the stored record with the incoming values (the previous version is kept for rollback).</summary>
    UpdateExisting,
    /// <summary>Keep the stored record exactly as it is and ignore the incoming row.</summary>
    KeepExisting,
    /// <summary>D19: keep the app's category correction; only the stored Excel value is refreshed.</summary>
    KeepAppCategory,
    /// <summary>D19: use the Excel category and remove the app's correction.</summary>
    UseExcelCategory,
}

/// <summary>One incoming row with its classification and the user's (changeable) decision.</summary>
public abstract class PlannedRow
{
    protected PlannedRow(MatchKind kind, string reason, IReadOnlyList<RowDecision> options, RowDecision suggested)
    {
        Kind = kind;
        Reason = reason;
        Options = options;
        Suggested = suggested;
        _decision = suggested;
    }

    public MatchKind Kind { get; }
    public string Reason { get; }
    public IReadOnlyList<RowDecision> Options { get; }
    public RowDecision Suggested { get; }

    private RowDecision _decision;
    public RowDecision Decision
    {
        get => _decision;
        set
        {
            if (!Options.Contains(value)) throw new ArgumentException($"{value} is not allowed for a {Kind} row.", nameof(value));
            _decision = value;
        }
    }

    /// <summary>Rows the user should look at before approving.</summary>
    public bool NeedsReview => Options.Count > 1;
    public abstract int SourceRow { get; }
}

public sealed class PlannedBankRow(BankRecord incoming, StoredBankRow? existing, MatchKind kind, string reason,
    IReadOnlyList<RowDecision> options, RowDecision suggested) : PlannedRow(kind, reason, options, suggested)
{
    public BankRecord Incoming { get; } = incoming;
    public StoredBankRow? Existing { get; } = existing;
    public override int SourceRow => Incoming.RowNumber;
}

public sealed class PlannedCostRow(CostRecord incoming, StoredCostRow? existing, MatchKind kind, string reason,
    IReadOnlyList<RowDecision> options, RowDecision suggested) : PlannedRow(kind, reason, options, suggested)
{
    public CostRecord Incoming { get; } = incoming;
    public StoredCostRow? Existing { get; } = existing;
    public override int SourceRow => Incoming.RowNumber;
}

/// <summary>Counts for one sheet, in the layout of SPEC §8.</summary>
public sealed record PlanSummary(
    int Incoming,
    int New,
    int PreviouslyImported,
    int ExactDuplicates,
    int PossibleDuplicates,
    int PotentialChanges,
    int Invalid,
    int NotInWorkbook)
{
    public static PlanSummary For(IReadOnlyCollection<PlannedRow> rows, DatasetSummary sheet, int notInWorkbook) => new(
        sheet.IncomingRows,
        rows.Count(r => r.Kind == MatchKind.New),
        rows.Count(r => r.Kind == MatchKind.PreviouslyImported),
        rows.Count(r => r.Kind == MatchKind.ExactDuplicate),
        rows.Count(r => r.Kind == MatchKind.PossibleDuplicate),
        rows.Count(r => r.Kind is MatchKind.PossibleChange or MatchKind.DescriptionFill or MatchKind.CategoryUpdate or MatchKind.CategoryConflict),
        sheet.InvalidRows,
        notInWorkbook);
}

/// <summary>
/// The import simulation compared against the history (SPEC §8). Decisions on rows can be changed until
/// the plan is applied. Applying is all-or-nothing.
/// </summary>
public sealed class ImportPlan(ImportPreview preview, long historyRevision,
    IReadOnlyList<PlannedBankRow> bank, IReadOnlyList<PlannedCostRow> costs, int bankNotInWorkbook, int costsNotInWorkbook)
{
    public ImportPreview Preview { get; } = preview;
    public long HistoryRevision { get; } = historyRevision;
    public IReadOnlyList<PlannedBankRow> Bank { get; } = bank;
    public IReadOnlyList<PlannedCostRow> Costs { get; } = costs;
    public PlanSummary BankSummary { get; } = PlanSummary.For(bank, preview.Bank, bankNotInWorkbook);
    public PlanSummary CostsSummary { get; } = PlanSummary.For(costs, preview.Costs, costsNotInWorkbook);

    public IEnumerable<PlannedRow> AllRows => Bank.Cast<PlannedRow>().Concat(Costs);
    public IEnumerable<PlannedRow> ReviewRows => AllRows.Where(r => r.NeedsReview);

    public int RowsToAdd => AllRows.Count(r => r.Decision == RowDecision.Add);
    public int RowsToUpdate => AllRows.Count(r => r.Decision is RowDecision.UpdateExisting or RowDecision.KeepAppCategory or RowDecision.UseExcelCategory);
    public bool HasChanges => RowsToAdd + RowsToUpdate > 0;
}
