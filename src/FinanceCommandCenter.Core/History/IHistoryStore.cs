using FinanceCommandCenter.Core.Import;

namespace FinanceCommandCenter.Core.History;

/// <summary>
/// The persistent history database (Phase 3). It only ever grows: rows are never deleted because a newer
/// workbook lacks them (D9). A rollback marks the rows of one batch as removed and reverts its changes,
/// without touching other batches or later corrections.
/// Implemented by the encrypted SQLite store (Windows app) and an in-memory store (online demo only).
/// </summary>
public interface IHistoryStore
{
    /// <summary>All active bank rows (every account profile) and Costs rows, oldest id first.</summary>
    IReadOnlyList<StoredBankRow> LoadBank();
    IReadOnlyList<StoredCostRow> LoadCosts();

    HistoryCounts GetCounts();

    /// <summary>Increases with every change to the history; a plan made at an older revision is refused.</summary>
    long GetRevision();

    IReadOnlyList<ImportBatchInfo> ListBatches();

    /// <summary>
    /// Applies the approved plan in ONE database transaction (all or nothing), records the batch,
    /// stores before/after versions of every changed row and remembers the sheet formats.
    /// Throws <see cref="StaleImportPlanException"/> if history changed after the plan was made.
    /// </summary>
    ImportBatchInfo ApplyImport(ImportPlan plan, DateTimeOffset now);

    /// <summary>Reverses one batch. Throws if it was already rolled back.</summary>
    RollbackResult Rollback(long batchId, DateTimeOffset now);

    /// <summary>Header aliases the user confirmed (normalised header → column key), per dataset.</summary>
    IReadOnlyDictionary<string, string> GetHeaderAliases(DatasetKind kind);
    void SaveHeaderAlias(DatasetKind kind, string header, string columnKey, DateTimeOffset now);

    RememberedFormat? GetRememberedFormat(DatasetKind kind);

    /// <summary>A manual category correction made in the app (kept apart from the imported value, D10).</summary>
    void SetCategoryOverride(long costId, string? category, string? categories2, DateTimeOffset now);
}

/// <summary>The history changed between making the plan and approving it. Analyse the workbook again.</summary>
public sealed class StaleImportPlanException()
    : Exception("Your history changed after this preview was made. Please check the workbook again before importing.");
