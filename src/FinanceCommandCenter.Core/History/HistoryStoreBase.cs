using System.Text.Json;
using FinanceCommandCenter.Core.Accounts;
using FinanceCommandCenter.Core.Costs;
using FinanceCommandCenter.Core.Import;
using FinanceCommandCenter.Core.Reconciliation;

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

    public abstract IReadOnlyList<AccountProfile> ListAccounts();
    protected abstract long InsertAccount(AccountProfile account, DateTimeOffset now);
    protected abstract void WriteAccount(AccountProfile account);
    protected abstract void DeleteAccount(long id);
    /// <summary>Active bank rows stored under this account key.</summary>
    protected abstract int CountAccountRows(string key);
    /// <summary>Audit trail of edits made in the app (accounts, tags, splits…). JSON never leaves the encrypted file.</summary>
    protected abstract void LogEdit(string subject, long id, string action, string? beforeJson, string? afterJson, DateTimeOffset now);

    protected abstract IReadOnlyList<(long CostId, string Tag)> ReadTags();
    /// <summary>Does nothing if the purchase already has the tag (any capitals).</summary>
    protected abstract void WriteTag(long costId, string tag, DateTimeOffset now);
    protected abstract void DeleteTag(long costId, string tag);
    protected abstract IReadOnlyList<(long CostId, CostSplit Part)> ReadSplits();
    protected abstract void ReplaceSplits(long costId, IReadOnlyList<CostSplit> parts);
    protected abstract IReadOnlyList<(string Category, string Categories2)> ReadCreatedCategories();
    protected abstract void WriteCategory(string category, string categories2, DateTimeOffset now);
    public abstract IReadOnlyList<MerchantRule> ListMerchantRules();
    protected abstract long InsertMerchantRule(string pattern, string merchant, DateTimeOffset now);
    protected abstract void DeleteMerchantRule(long id);
    public abstract IReadOnlyList<ReconMatch> ListReconMatches();
    protected abstract long InsertReconMatch(ReconMatch match);
    protected abstract void WriteReconReversed(long id, DateTimeOffset reversedUtc);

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

    // ---- Costs management ----
    public void SetCategoryOverrides(IReadOnlyCollection<long> costIds, string? category, string? categories2, DateTimeOffset now)
    {
        var reset = category is null && categories2 is null;
        var (c, c2) = reset ? ("", "") : CostRules.CleanCategory(category, categories2);
        InTransaction(() =>
        {
            var changed = false;
            foreach (var id in costIds.Distinct())
            {
                var existing = FindCost(id) ?? throw new CostRuleException("A selected purchase no longer exists. Refresh and try again.");
                // §G1: the correction only stores what differs from Excel; equal to Excel = no correction.
                var updated = reset || (c == existing.Category && c2 == existing.Categories2)
                    ? existing with { CategoryOverride = null, Categories2Override = null }
                    : existing with { CategoryOverride = c, Categories2Override = c2 };
                if (updated == existing) continue;
                UpdateCost(updated);
                AddVersion(null, DatasetKind.Costs, id, Serialize(existing), Serialize(updated),
                    reset ? "Category reset to the Excel value" : "Category corrected in the app", now);
                changed = true;
            }
            if (changed) SetRevision(GetRevision() + 1);
        });
    }

    public IReadOnlyDictionary<long, IReadOnlyList<string>> LoadTags()
    {
        var active = LoadCosts().Select(r => r.Id).ToHashSet();
        return ReadTags().Where(t => active.Contains(t.CostId)).GroupBy(t => t.CostId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(t => t.Tag).OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToList());
    }

    public void AddTag(IReadOnlyCollection<long> costIds, string tag, DateTimeOffset now)
    {
        var clean = CostRules.CleanTag(tag);
        InTransaction(() =>
        {
            // Reuse the spelling already in use ("food" becomes "Food" if that exists).
            var spelling = ReadTags().Select(t => t.Tag).FirstOrDefault(t => string.Equals(t, clean, StringComparison.OrdinalIgnoreCase)) ?? clean;
            foreach (var id in costIds.Distinct())
            {
                if (FindCost(id) is null) throw new CostRuleException("A selected purchase no longer exists. Refresh and try again.");
                WriteTag(id, spelling, now);
            }
            LogEdit("tag", 0, $"added to {costIds.Count} purchase(s)", null, JsonSerializer.Serialize(new { tag = spelling, ids = costIds }, Json), now);
        });
    }

    public void RemoveTag(IReadOnlyCollection<long> costIds, string tag, DateTimeOffset now)
    {
        var clean = CostRules.CleanTag(tag);
        InTransaction(() =>
        {
            foreach (var id in costIds.Distinct()) DeleteTag(id, clean);
            LogEdit("tag", 0, $"removed from {costIds.Count} purchase(s)", JsonSerializer.Serialize(new { tag = clean, ids = costIds }, Json), null, now);
        });
    }

    public IReadOnlyDictionary<long, IReadOnlyList<CostSplit>> LoadSplits()
    {
        var active = LoadCosts().Select(r => r.Id).ToHashSet();
        return ReadSplits().Where(s => active.Contains(s.CostId)).GroupBy(s => s.CostId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<CostSplit>)g.Select(s => s.Part).OrderBy(p => p.PartNo).ToList());
    }

    public void SetSplit(long costId, IReadOnlyList<CostSplit> parts, DateTimeOffset now) => InTransaction(() =>
    {
        var cost = FindCost(costId) ?? throw new CostRuleException("This purchase no longer exists.");
        var clean = CostRules.ValidateSplit(cost.Cost, cost.Currency, parts);
        var before = ReadSplits().Where(s => s.CostId == costId).Select(s => s.Part).OrderBy(p => p.PartNo).ToList();
        if (before.SequenceEqual(clean)) return;
        ReplaceSplits(costId, clean);
        LogEdit("split", costId, clean.Count == 0 ? "removed" : "saved",
            before.Count == 0 ? null : JsonSerializer.Serialize(before, Json), clean.Count == 0 ? null : JsonSerializer.Serialize(clean, Json), now);
    });

    public IReadOnlyList<CategoryInfo> ListCategories()
    {
        var splits = LoadSplits();
        var used = new Dictionary<(string, string), int>();
        foreach (var r in LoadCosts())
        {
            if (splits.TryGetValue(r.Id, out var parts))
                foreach (var key in parts.Select(p => (p.Category, p.Categories2)).Distinct()) used[key] = used.GetValueOrDefault(key) + 1;
            else
                used[(r.EffectiveCategory, r.EffectiveCategories2)] = used.GetValueOrDefault((r.EffectiveCategory, r.EffectiveCategories2)) + 1;
        }
        var created = ReadCreatedCategories().ToHashSet();
        return used.Keys.Union(created)
            .Select(k => new CategoryInfo(k.Item1, k.Item2, used.GetValueOrDefault(k), created.Contains(k)))
            .OrderBy(c => c.Category, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Categories2, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public void CreateCategory(string category, string categories2, DateTimeOffset now)
    {
        var (c, c2) = CostRules.CleanCategory(category, categories2);
        InTransaction(() =>
        {
            if (ListCategories().Any(x => string.Equals(x.Category, c, StringComparison.OrdinalIgnoreCase) &&
                                          string.Equals(x.Categories2, c2, StringComparison.OrdinalIgnoreCase)))
                throw new CostRuleException(c2.Length == 0 ? $"The category '{c}' already exists." : $"The category '{c} / {c2}' already exists.");
            WriteCategory(c, c2, now);
            LogEdit("category", 0, "created", null, JsonSerializer.Serialize(new { category = c, categories2 = c2 }, Json), now);
        });
    }

    public MerchantRule AddMerchantRule(string pattern, string merchant, DateTimeOffset now)
    {
        var (p, m) = CostRules.CleanMerchantRule(pattern, merchant);
        MerchantRule? result = null;
        InTransaction(() =>
        {
            if (ListMerchantRules().Any(r => string.Equals(r.Pattern, p, StringComparison.OrdinalIgnoreCase)))
                throw new CostRuleException($"There is already a rule for '{p}'.");
            result = new MerchantRule(InsertMerchantRule(p, m, now), p, m);
            LogEdit("merchant rule", result.Id, "added", null, JsonSerializer.Serialize(result, Json), now);
        });
        return result!;
    }

    public void RemoveMerchantRule(long id, DateTimeOffset now) => InTransaction(() =>
    {
        var rule = ListMerchantRules().FirstOrDefault(r => r.Id == id) ?? throw new CostRuleException("That rule no longer exists.");
        DeleteMerchantRule(id);
        LogEdit("merchant rule", id, "removed", JsonSerializer.Serialize(rule, Json), null, now);
    });

    // ---- Reconciliation (Phase 5) ----
    public IReadOnlyList<ReconMatch> AddReconMatches(IReadOnlyList<ReconRequest> requests, DateTimeOffset now)
    {
        if (requests.Count == 0) return [];
        var result = new List<ReconMatch>();
        InTransaction(() =>
        {
            var bank = LoadBank().ToDictionary(b => b.Id);
            var costs = LoadCosts().ToDictionary(c => c.Id);
            var state = ReconState.Build(bank.Values, costs.Values, ListReconMatches());
            // Broken decisions (rows rolled back) still hold their remaining rows until the user undoes them.
            var takenBank = state.BankDecision.Keys.Concat(state.Broken.SelectMany(m => m.BankIds)).ToHashSet();
            var takenCosts = state.CostDecision.Keys.Concat(state.Broken.SelectMany(m => m.CostIds)).ToHashSet();
            foreach (var request in requests)
            {
                var clean = ReconRules.Validate(request, bank, costs, takenBank, takenCosts);
                var match = new ReconMatch(0, clean.Kind, clean.BankIds, clean.CostIds, clean.Note, clean.FromSuggestion, now, null);
                match = match with { Id = InsertReconMatch(match) };
                if (match.Kind != ReconKind.Dismissed)
                {
                    takenBank.UnionWith(match.BankIds);
                    takenCosts.UnionWith(match.CostIds);
                }
                LogEdit("reconciliation", match.Id, "confirmed", null, JsonSerializer.Serialize(match, Json), now);
                result.Add(match);
            }
        });
        return result;
    }

    public void ReverseReconMatch(long id, DateTimeOffset now) => InTransaction(() =>
    {
        var match = ListReconMatches().FirstOrDefault(m => m.Id == id) ?? throw new ReconRuleException("That match no longer exists.");
        if (!match.IsActive) throw new ReconRuleException("This match was already undone.");
        WriteReconReversed(id, now);
        LogEdit("reconciliation", id, "undone", JsonSerializer.Serialize(match, Json), null, now);
    });

    // ---- Account profiles ----
    public AccountProfile AddAccount(AccountProfileInput input, DateTimeOffset now)
    {
        AccountProfile? result = null;
        InTransaction(() =>
        {
            var clean = AccountRules.Validate(input, ListAccounts());
            var account = new AccountProfile(0, "acct-" + Guid.NewGuid().ToString("N")[..16], clean.Name, clean.Currency, clean.Type, clean.Group, false);
            result = account with { Id = InsertAccount(account, now) };
            LogEdit("account", result.Id, "added", null, JsonSerializer.Serialize(result, Json), now);
            SetRevision(GetRevision() + 1);
        });
        return result!;
    }

    public AccountProfile UpdateAccount(long id, AccountProfileInput input, DateTimeOffset now)
    {
        AccountProfile? result = null;
        InTransaction(() =>
        {
            var all = ListAccounts();
            var existing = all.FirstOrDefault(a => a.Id == id) ?? throw new AccountRuleException("That account no longer exists.");
            var clean = AccountRules.Validate(input, all.Where(a => a.Id != id));
            if (clean.Currency != existing.Currency && CountAccountRows(existing.Key) > 0)
                throw new AccountRuleException(
                    $"The currency of '{existing.Name}' cannot be changed because it already has transactions in {existing.Currency}. " +
                    "Changing it would re-label those amounts. Create a separate account for the other currency instead.");
            result = existing with { Name = clean.Name, Currency = clean.Currency, Type = clean.Type, Group = clean.Group };
            if (result == existing) return;
            WriteAccount(result);
            LogEdit("account", id, "edited", JsonSerializer.Serialize(existing, Json), JsonSerializer.Serialize(result, Json), now);
            SetRevision(GetRevision() + 1);
        });
        return result!;
    }

    public void SetDefaultAccount(long id, DateTimeOffset now) => InTransaction(() =>
    {
        var all = ListAccounts();
        var target = all.FirstOrDefault(a => a.Id == id) ?? throw new AccountRuleException("That account no longer exists.");
        if (target.IsDefault) return;
        foreach (var a in all.Where(a => a.IsDefault)) WriteAccount(a with { IsDefault = false });
        WriteAccount(target with { IsDefault = true });
        LogEdit("account", id, "made default", null, null, now);
        SetRevision(GetRevision() + 1);
    });

    public void RemoveAccount(long id, DateTimeOffset now) => InTransaction(() =>
    {
        var target = ListAccounts().FirstOrDefault(a => a.Id == id) ?? throw new AccountRuleException("That account no longer exists.");
        if (target.IsDefault) throw new AccountRuleException("The default account cannot be removed. Make another account the default first.");
        var rows = CountAccountRows(target.Key);
        if (rows > 0) throw new AccountRuleException($"'{target.Name}' has {rows} transaction(s) and cannot be removed. Your history is never deleted.");
        DeleteAccount(id);
        LogEdit("account", id, "removed", JsonSerializer.Serialize(target, Json), null, now);
        SetRevision(GetRevision() + 1);
    });

    protected static IReadOnlyList<AccountProfile> SortAccounts(IEnumerable<AccountProfile> accounts) =>
        accounts.OrderByDescending(a => a.IsDefault).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();

    private static StoredCostRow DropOverrideIfSame(StoredCostRow r) =>
        r.EffectiveCategory == r.Category && r.EffectiveCategories2 == r.Categories2
            ? r with { CategoryOverride = null, Categories2Override = null }
            : r;

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
    protected static string Serialize(StoredBankRow r) => JsonSerializer.Serialize(r, Json);
    protected static string Serialize(StoredCostRow r) => JsonSerializer.Serialize(r, Json);
}
