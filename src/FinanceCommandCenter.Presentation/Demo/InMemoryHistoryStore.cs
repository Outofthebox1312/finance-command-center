using FinanceCommandCenter.Core.Accounts;
using FinanceCommandCenter.Core.Costs;
using FinanceCommandCenter.Core.History;
using FinanceCommandCenter.Core.Import;
using FinanceCommandCenter.Core.Reconciliation;

namespace FinanceCommandCenter.Presentation.Demo;

/// <summary>
/// History kept in browser memory, used ONLY by the online demo (D35). It follows exactly the same import
/// and rollback rules as the encrypted database (both inherit <see cref="HistoryStoreBase"/>, and both pass
/// the same contract tests). A transaction is simulated by restoring a copy of the state on failure.
/// </summary>
public sealed class InMemoryHistoryStore : HistoryStoreBase
{
    private sealed record State(
        List<(StoredBankRow Row, bool Active)> Bank,
        List<(StoredCostRow Row, bool Active)> Costs,
        List<ImportBatchInfo> Batches,
        List<(long? Batch, DatasetKind Kind, long Id, string Before, string After)> Versions,
        Dictionary<(DatasetKind, string), string> Aliases,
        Dictionary<DatasetKind, RememberedFormat> Formats,
        List<AccountProfile> Accounts,
        List<(long CostId, string Tag)> Tags,
        List<(long CostId, CostSplit Part)> Splits,
        List<(string, string)> Categories,
        List<MerchantRule> Merchants,
        List<ReconMatch> Recon,
        long Revision,
        long NextId)
    {
        public State Copy() => new([.. Bank], [.. Costs], [.. Batches], [.. Versions], new(Aliases), new(Formats), [.. Accounts],
            [.. Tags], [.. Splits], [.. Categories], [.. Merchants], [.. Recon], Revision, NextId);
    }

    private State _s = new([], [], [], [], [], [], [AccountRules.DefaultProfile(1)], [], [], [], [], [], 0, 2);
    private bool _inTx;

    protected override void InTransaction(Action work)
    {
        if (_inTx) { work(); return; }
        var backup = _s.Copy();
        _inTx = true;
        try { work(); }
        catch { _s = backup; throw; }
        finally { _inTx = false; }
    }

    public override IReadOnlyList<StoredBankRow> LoadBank() => _s.Bank.Where(x => x.Active).Select(x => x.Row).ToList();
    public override IReadOnlyList<StoredCostRow> LoadCosts() => _s.Costs.Where(x => x.Active).Select(x => x.Row).ToList();
    public override IReadOnlyList<ImportBatchInfo> ListBatches() => _s.Batches.OrderByDescending(b => b.Id).ToList();
    public override long GetRevision() => _s.Revision;
    protected override void SetRevision(long revision) => _s = _s with { Revision = revision };
    protected override StoredBankRow? FindBank(long id) => _s.Bank.FirstOrDefault(x => x.Active && x.Row.Id == id).Row;
    protected override StoredCostRow? FindCost(long id) => _s.Costs.FirstOrDefault(x => x.Active && x.Row.Id == id).Row;

    private long NextId()
    {
        var id = _s.NextId;
        _s = _s with { NextId = id + 1 };
        return id;
    }

    protected override long InsertBatch(ImportBatchInfo batch)
    {
        var id = _s.Batches.Count + 1;
        _s.Batches.Add(batch with { Id = id });
        return id;
    }

    protected override void UpdateBatch(ImportBatchInfo batch) =>
        _s.Batches[_s.Batches.FindIndex(b => b.Id == batch.Id)] = batch;

    protected override long InsertBank(StoredBankRow row, IReadOnlyDictionary<string, string> original)
    {
        var id = NextId();
        _s.Bank.Add((row with { Id = id }, true));
        return id;
    }

    protected override long InsertCost(StoredCostRow row, IReadOnlyDictionary<string, string> original)
    {
        var id = NextId();
        _s.Costs.Add((row with { Id = id }, true));
        return id;
    }

    protected override void UpdateBank(StoredBankRow row)
    {
        var i = _s.Bank.FindIndex(x => x.Active && x.Row.Id == row.Id);
        if (i < 0) throw new InvalidOperationException("Bank record not found.");
        _s.Bank[i] = (row, true);
    }

    protected override void UpdateCost(StoredCostRow row)
    {
        var i = _s.Costs.FindIndex(x => x.Active && x.Row.Id == row.Id);
        if (i < 0) throw new InvalidOperationException("Costs record not found.");
        _s.Costs[i] = (row, true);
    }

    protected override void AddVersion(long? batchId, DatasetKind kind, long recordId, string beforeJson, string afterJson, string reason, DateTimeOffset now) =>
        _s.Versions.Add((batchId, kind, recordId, beforeJson, afterJson));

    protected override IReadOnlyList<(DatasetKind Kind, long RecordId, string BeforeJson, string AfterJson)> VersionsOf(long batchId) =>
        _s.Versions.Where(v => v.Batch == batchId).Select(v => (v.Kind, v.Id, v.Before, v.After)).ToList();

    protected override int MarkRowsRolledBack(long batchId)
    {
        var n = 0;
        for (var i = 0; i < _s.Bank.Count; i++)
            if (_s.Bank[i].Active && _s.Bank[i].Row.BatchId == batchId) { _s.Bank[i] = (_s.Bank[i].Row, false); n++; }
        for (var i = 0; i < _s.Costs.Count; i++)
            if (_s.Costs[i].Active && _s.Costs[i].Row.BatchId == batchId) { _s.Costs[i] = (_s.Costs[i].Row, false); n++; }
        return n;
    }

    public override IReadOnlyList<AccountProfile> ListAccounts() => SortAccounts(_s.Accounts);

    protected override long InsertAccount(AccountProfile account, DateTimeOffset now)
    {
        var id = NextId();
        _s.Accounts.Add(account with { Id = id });
        return id;
    }

    protected override void WriteAccount(AccountProfile account)
    {
        var i = _s.Accounts.FindIndex(a => a.Id == account.Id);
        if (i < 0) throw new InvalidOperationException("Account not found.");
        _s.Accounts[i] = account;
    }

    protected override void DeleteAccount(long id) => _s.Accounts.RemoveAll(a => a.Id == id);
    protected override int CountAccountRows(string key) => _s.Bank.Count(x => x.Active && x.Row.AccountProfile == key);
    protected override void LogEdit(string subject, long id, string action, string? beforeJson, string? afterJson, DateTimeOffset now) { }

    protected override IReadOnlyList<(long CostId, string Tag)> ReadTags() => [.. _s.Tags];

    protected override void WriteTag(long costId, string tag, DateTimeOffset now)
    {
        if (!_s.Tags.Any(t => t.CostId == costId && string.Equals(t.Tag, tag, StringComparison.OrdinalIgnoreCase))) _s.Tags.Add((costId, tag));
    }

    protected override void DeleteTag(long costId, string tag) =>
        _s.Tags.RemoveAll(t => t.CostId == costId && string.Equals(t.Tag, tag, StringComparison.OrdinalIgnoreCase));

    protected override IReadOnlyList<(long CostId, CostSplit Part)> ReadSplits() => [.. _s.Splits];

    protected override void ReplaceSplits(long costId, IReadOnlyList<CostSplit> parts)
    {
        _s.Splits.RemoveAll(x => x.CostId == costId);
        _s.Splits.AddRange(parts.Select(p => (costId, p)));
    }

    protected override IReadOnlyList<(string Category, string Categories2)> ReadCreatedCategories() => [.. _s.Categories];
    protected override void WriteCategory(string category, string categories2, DateTimeOffset now) => _s.Categories.Add((category, categories2));
    public override IReadOnlyList<MerchantRule> ListMerchantRules() =>
        _s.Merchants.OrderBy(m => m.Merchant, StringComparer.Ordinal).ThenBy(m => m.Pattern, StringComparer.Ordinal).ToList();

    protected override long InsertMerchantRule(string pattern, string merchant, DateTimeOffset now)
    {
        var id = NextId();
        _s.Merchants.Add(new MerchantRule(id, pattern, merchant));
        return id;
    }

    protected override void DeleteMerchantRule(long id) => _s.Merchants.RemoveAll(m => m.Id == id);

    public override IReadOnlyList<ReconMatch> ListReconMatches() => _s.Recon.OrderBy(m => m.Id).ToList();

    protected override long InsertReconMatch(ReconMatch match)
    {
        var id = NextId();
        _s.Recon.Add(match with { Id = id, BankIds = [.. match.BankIds.Order()], CostIds = [.. match.CostIds.Order()] });
        return id;
    }

    protected override void WriteReconReversed(long id, DateTimeOffset reversedUtc)
    {
        var i = _s.Recon.FindIndex(m => m.Id == id && m.IsActive);
        if (i < 0) throw new InvalidOperationException("Match not found.");
        _s.Recon[i] = _s.Recon[i] with { ReversedUtc = reversedUtc };
    }

    protected override void SaveFormat(RememberedFormat format, DateTimeOffset now) => _s.Formats[format.Kind] = format;
    public override RememberedFormat? GetRememberedFormat(DatasetKind kind) => _s.Formats.GetValueOrDefault(kind);

    public override IReadOnlyDictionary<string, string> GetHeaderAliases(DatasetKind kind) =>
        _s.Aliases.Where(kv => kv.Key.Item1 == kind).ToDictionary(kv => kv.Key.Item2, kv => kv.Value);

    protected override void WriteHeaderAlias(DatasetKind kind, string normalizedHeader, string columnKey, DateTimeOffset now) =>
        _s.Aliases[(kind, normalizedHeader)] = columnKey;
}
