using System.Text.Json;
using FinanceCommandCenter.Core.Import;

namespace FinanceCommandCenter.Core.History;

/// <summary>
/// The import and rollback rules, written once (FORMULAS.md §E5–E6). Concrete stores only persist rows:
/// the encrypted SQLite store for the Windows app and an in-memory store for the online demo.
/// </summary>
public abstract class HistoryStoreBase : IHistoryStore
{
    protected static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    // ---- persistence primitives ----
    /// <summary>Runs <paramref name="work"/> atomically: everything is saved, or nothing is.</summary>
    protected abstract void InTransaction(Action work);
    public abstract IReadOnlyList<StoredBankRow> LoadBank();
    public abstract IReadOnlyList<StoredCostRow> LoadCosts();
    public abstract IReadOnlyList<ImportBatchInfo> ListBatches();
    public abstract long GetRevision();
    protected abstract void SetRevision(long revision);
    /// <summary>Active rows only.</summary>
    protected abstract StoredBankRow? FindBank(long id);
    protected abstract StoredCostRow? FindCost(long id);
    protected abstract long InsertBatch(ImportBatchInfo batch);
    protected abstract void UpdateBatch(ImportBatchInfo batch);
    protected abstract long InsertBank(StoredBankRow row, IReadOnlyDictionary<string, string> original);
    protected abstract long InsertCost(StoredCostRow row, IReadOnlyDictionary<string, string> original);
    protected abstract void UpdateBank(StoredBankRow row);
    protected abstract void UpdateCost(StoredCostRow row);
    protected abstract void AddVersion(long? batchId, DatasetKind kind, long recordId, string beforeJson, string afterJson, string reason, DateTimeOffset now);
    /// <summary>Versions recorded by one batch, oldest first.</summary>
    protected abstract IReadOnlyList<(DatasetKind Kind, long RecordId, string BeforeJson, string AfterJson)> VersionsOf(long batchId);
    /// <summary>Marks every row the batch added as rolled back; returns how many.</summary>
    protected abstract int MarkRowsRolledBack(long batchId);
    protected abstract void SaveFormat(RememberedFormat format, DateTimeOffset now);
    public abstract RememberedFormat? GetRememberedFormat(DatasetKind kind);
    public abstract IReadOnlyDictionary<string, string> GetHeaderAliases(DatasetKind kind);
    protected abstract void WriteHeaderAlias(DatasetKind kind, string normalizedHeader, string columnKey, DateTimeOffset now);

    public virtual HistoryCounts GetCounts()
    {
        var bank = LoadBank();
        var costs = LoadCosts();
        return new HistoryCounts(bank.Count, costs.Count, ListBatches().Count(b => !b.IsRolledBack),
            bank.Count > 0 ? bank.Min(r => r.TransactionDate) : null, bank.Count > 0 ? bank.Max(r => r.TransactionDate) : null,
            costs.Count > 0 ? costs.Min(r => r.Date) : null, costs.Count > 0 ? costs.Max(r => r.Date) : null);
    }

    public void SaveHeaderAlias(DatasetKind kind, string header, string columnKey, DateTimeOffset now)
    {
        var normalized = Schemas.NormalizeHeader(header);
        var schema = kind == DatasetKind.Bank ? Schemas.Bank : Schemas.Costs;
        if (normalized.Length == 0) throw new ArgumentException("The header is empty.", nameof(header));
        if (schema.Columns.All(c => c.Key != columnKey)) throw new ArgumentException("Unknown column.", nameof(columnKey));
        if (schema.Columns.Any(c => Schemas.NormalizeHeader(c.Header) == normalized))
            throw new ArgumentException("That header is already the name of a column in the format.", nameof(header));
        InTransaction(() => WriteHeaderAlias(kind, normalized, columnKey, now));
    }

    public ImportBatchInfo ApplyImport(ImportPlan plan, DateTimeOffset now)
    {
        ImportBatchInfo? result = null;
        InTransaction(() =>
        {
            if (GetRevision() != plan.HistoryRevision) throw new StaleImportPlanException();
            var p = plan.Preview;
            var batch = new ImportBatchInfo(0, p.FileName, p.FileSize, now, p.Profile.AccountName, 0, 0, 0, 0, null);
            var batchId = InsertBatch(batch);
            int bankAdded = 0, bankUpdated = 0, costsAdded = 0, costsUpdated = 0;
            var reason = $"Import #{batchId}: {p.FileName}";

            foreach (var row in plan.Bank)
            {
                var r = row.Incoming;
                switch (row.Decision)
                {
                    case RowDecision.Add:
                        InsertBank(new StoredBankRow(0, p.Profile.AccountName, p.Profile.Currency, r.TransactionDate, r.ValueDate,
                            r.InitialAmount, r.Cost, r.AmountLeft, NullIfEmpty(r.Description), batchId, r.RowNumber), r.Original);
                        bankAdded++;
                        break;
                    case RowDecision.UpdateExisting:
                        var existing = FindBank(row.Existing!.Id) ?? throw new StaleImportPlanException();
                        if (existing != row.Existing) throw new StaleImportPlanException();
                        var updated = row.Kind == MatchKind.DescriptionFill
                            ? existing with { Description = NullIfEmpty(r.Description) }
                            : existing with
                            {
                                TransactionDate = r.TransactionDate, ValueDate = r.ValueDate, InitialAmount = r.InitialAmount,
                                Cost = r.Cost, AmountLeft = r.AmountLeft, Description = NullIfEmpty(r.Description) ?? existing.Description,
                            };
                        if (updated == existing) break;
                        UpdateBank(updated);
                        AddVersion(batchId, DatasetKind.Bank, existing.Id, Serialize(existing), Serialize(updated), reason, now);
                        bankUpdated++;
                        break;
                }
            }

            foreach (var row in plan.Costs)
            {
                var r = row.Incoming;
                if (row.Decision == RowDecision.Add)
                {
                    InsertCost(new StoredCostRow(0, r.Date, r.Description, r.Category, r.Categories2, r.Cost, r.Currency, r.Name1, r.Name2,
                        null, null, batchId, r.RowNumber), r.Original);
                    costsAdded++;
                    continue;
                }
                if (row.Decision is RowDecision.Skip or RowDecision.KeepExisting) continue;

                var existing = FindCost(row.Existing!.Id) ?? throw new StaleImportPlanException();
                if (existing != row.Existing) throw new StaleImportPlanException();
                var excelCategories = existing with { Category = r.Category, Categories2 = r.Categories2 };
                var updated = row.Decision switch
                {
                    RowDecision.UseExcelCategory => excelCategories with { CategoryOverride = null, Categories2Override = null },
                    RowDecision.KeepAppCategory => excelCategories,
                    _ when row.Kind == MatchKind.CategoryUpdate => DropOverrideIfSame(excelCategories),
                    _ => excelCategories with
                    {
                        Date = r.Date, Description = r.Description, Cost = r.Cost, Currency = r.Currency, Name1 = r.Name1, Name2 = r.Name2,
                    },
                };
                if (updated == existing) continue;
                UpdateCost(updated);
                AddVersion(batchId, DatasetKind.Costs, existing.Id, Serialize(existing), Serialize(updated), reason, now);
                costsUpdated++;
            }

            result = batch with { Id = batchId, BankAdded = bankAdded, BankUpdated = bankUpdated, CostsAdded = costsAdded, CostsUpdated = costsUpdated };
            UpdateBatch(result);
            foreach (var d in new[] { p.Bank.Detection, p.Costs.Detection }.Where(d => d.IsUsable))
                SaveFormat(new RememberedFormat(d.Kind, d.SheetName!, d.HeaderRowNumber, d.ColumnIndexes), now);
            SetRevision(GetRevision() + 1);
        });
        return result!;
    }

    public RollbackResult Rollback(long batchId, DateTimeOffset now)
    {
        RollbackResult? result = null;
        InTransaction(() =>
        {
            var batch = ListBatches().FirstOrDefault(b => b.Id == batchId) ?? throw new ArgumentException("No such import.", nameof(batchId));
            if (batch.IsRolledBack) throw new InvalidOperationException("This import was already rolled back.");
            int reverted = 0, kept = 0;
            var reason = $"Rollback of import #{batchId}";
            foreach (var v in VersionsOf(batchId).Reverse())
            {
                if (v.Kind == DatasetKind.Bank)
                {
                    var current = FindBank(v.RecordId);
                    var before = JsonSerializer.Deserialize<StoredBankRow>(v.BeforeJson, Json)!;
                    if (current is not null && current == JsonSerializer.Deserialize<StoredBankRow>(v.AfterJson, Json))
                    {
                        UpdateBank(before);
                        AddVersion(null, DatasetKind.Bank, v.RecordId, Serialize(current), v.BeforeJson, reason, now);
                        reverted++;
                    }
                    else kept++;
                }
                else
                {
                    var current = FindCost(v.RecordId);
                    var before = JsonSerializer.Deserialize<StoredCostRow>(v.BeforeJson, Json)!;
                    if (current is not null && current == JsonSerializer.Deserialize<StoredCostRow>(v.AfterJson, Json))
                    {
                        UpdateCost(before);
                        AddVersion(null, DatasetKind.Costs, v.RecordId, Serialize(current), v.BeforeJson, reason, now);
                        reverted++;
                    }
                    else kept++;
                }
            }
            var removed = MarkRowsRolledBack(batchId);
            UpdateBatch(batch with { RolledBackUtc = now });
            SetRevision(GetRevision() + 1);
            result = new RollbackResult(batchId, removed, reverted, kept);
        });
        return result!;
    }

    public void SetCategoryOverride(long costId, string? category, string? categories2, DateTimeOffset now) =>
        InTransaction(() =>
        {
            var existing = FindCost(costId) ?? throw new ArgumentException("No such Costs record.", nameof(costId));
            var updated = existing with { CategoryOverride = category, Categories2Override = categories2 };
            if (updated == existing) return;
            UpdateCost(updated);
            AddVersion(null, DatasetKind.Costs, costId, Serialize(existing), Serialize(updated), "Category corrected in the app", now);
            SetRevision(GetRevision() + 1);
        });

    private static StoredCostRow DropOverrideIfSame(StoredCostRow r) =>
        r.EffectiveCategory == r.Category && r.EffectiveCategories2 == r.Categories2
            ? r with { CategoryOverride = null, Categories2Override = null }
            : r;

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
    protected static string Serialize(StoredBankRow r) => JsonSerializer.Serialize(r, Json);
    protected static string Serialize(StoredCostRow r) => JsonSerializer.Serialize(r, Json);
}
