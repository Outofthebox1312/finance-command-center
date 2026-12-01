using FinanceCommandCenter.Core.Accounts;
using FinanceCommandCenter.Core.Costs;
using FinanceCommandCenter.Core.Import;
using FinanceCommandCenter.Core.Reconciliation;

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

    // ---- Account profiles (Phase 4, SPEC §15). Rule violations throw AccountRuleException. ----
    /// <summary>All accounts, default first, then by name. There is always at least one (the default).</summary>
    IReadOnlyList<AccountProfile> ListAccounts();
    AccountProfile AddAccount(AccountProfileInput input, DateTimeOffset now);
    /// <summary>The currency can only change while the account has no transactions.</summary>
    AccountProfile UpdateAccount(long id, AccountProfileInput input, DateTimeOffset now);
    /// <summary>The default account is pre-selected for new imports.</summary>
    void SetDefaultAccount(long id, DateTimeOffset now);
    /// <summary>Only an account without transactions that is not the default can be removed.</summary>
    void RemoveAccount(long id, DateTimeOffset now);

    // ---- Costs management (Phase 4, SPEC §9). Rule violations throw CostRuleException. ----
    /// <summary>
    /// Sets the app's category for several purchases in one transaction (bulk edit). A value equal to the
    /// Excel value clears the correction; <c>null, null</c> resets to the Excel values.
    /// </summary>
    void SetCategoryOverrides(IReadOnlyCollection<long> costIds, string? category, string? categories2, DateTimeOffset now);

    /// <summary>Tags per active purchase id.</summary>
    IReadOnlyDictionary<long, IReadOnlyList<string>> LoadTags();
    /// <summary>Adds a tag to every purchase (ignoring capitals; an existing spelling of the tag is reused).</summary>
    void AddTag(IReadOnlyCollection<long> costIds, string tag, DateTimeOffset now);
    void RemoveTag(IReadOnlyCollection<long> costIds, string tag, DateTimeOffset now);

    /// <summary>Split parts per active purchase id.</summary>
    IReadOnlyDictionary<long, IReadOnlyList<CostSplit>> LoadSplits();
    /// <summary>Replaces the split of a purchase; an empty list removes it. Parts must add up exactly (FORMULAS.md §G2).</summary>
    void SetSplit(long costId, IReadOnlyList<CostSplit> parts, DateTimeOffset now);

    /// <summary>Categories used by purchases (Excel or corrected, including split parts) plus those created in the app.</summary>
    IReadOnlyList<CategoryInfo> ListCategories();
    void CreateCategory(string category, string categories2, DateTimeOffset now);

    IReadOnlyList<MerchantRule> ListMerchantRules();
    MerchantRule AddMerchantRule(string pattern, string merchant, DateTimeOffset now);
    void RemoveMerchantRule(long id, DateTimeOffset now);

    // ---- Reconciliation (Phase 5, SPEC §14). Rule violations throw ReconRuleException. ----
    /// <summary>Every decision ever made, including undone ones (match history), oldest first.</summary>
    IReadOnlyList<ReconMatch> ListReconMatches();
    /// <summary>Saves several decisions in ONE transaction (all or nothing). Imported rows are never changed.</summary>
    IReadOnlyList<ReconMatch> AddReconMatches(IReadOnlyList<ReconRequest> requests, DateTimeOffset now);
    /// <summary>Undoes a decision: it stays in the match history, marked as undone, and its rows return to "to review".</summary>
    void ReverseReconMatch(long id, DateTimeOffset now);
}

/// <summary>The history changed between making the plan and approving it. Analyse the workbook again.</summary>
public sealed class StaleImportPlanException()
    : Exception("Your history changed after this preview was made. Please check the workbook again before importing.");
