using System.Globalization;
using System.Text.Json;
using FinanceCommandCenter.Core.Accounts;
using FinanceCommandCenter.Core.Costs;
using FinanceCommandCenter.Core.History;
using FinanceCommandCenter.Core.Import;
using FinanceCommandCenter.Core.Reconciliation;
using Microsoft.Data.Sqlite;

namespace FinanceCommandCenter.Data.History;

/// <summary>
/// The history database inside the encrypted SQLite file (schema v2). Every import runs in one SQLite
/// transaction, so a failure part-way leaves the database exactly as it was. Money is stored as exact
/// decimal text; nothing is ever converted to floating point.
/// </summary>
public sealed class SqliteHistoryStore(Func<SqliteConnection> connection) : HistoryStoreBase
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private SqliteTransaction? _tx;

    private SqliteCommand Cmd(string sql, params (string Name, object? Value)[] args)
    {
        var cmd = connection().CreateCommand();
        cmd.Transaction = _tx;
        cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    private int Exec(string sql, params (string, object?)[] args)
    {
        using var cmd = Cmd(sql, args);
        return cmd.ExecuteNonQuery();
    }

    private long InsertReturningId(string sql, params (string, object?)[] args)
    {
        using var cmd = Cmd(sql + " RETURNING id;", args);
        return Convert.ToInt64(cmd.ExecuteScalar(), Inv);
    }

    private List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params (string, object?)[] args)
    {
        using var cmd = Cmd(sql, args);
        using var reader = cmd.ExecuteReader();
        var list = new List<T>();
        while (reader.Read()) list.Add(map(reader));
        return list;
    }

    protected override void InTransaction(Action work)
    {
        if (_tx is not null) { work(); return; }
        _tx = connection().BeginTransaction();
        try
        {
            work();
            _tx.Commit();
        }
        catch
        {
            _tx.Rollback();
            throw;
        }
        finally
        {
            _tx.Dispose();
            _tx = null;
        }
    }

    // ---- conversions ----
    private static string D(decimal v) => v.ToString(Inv);
    private static decimal D(string s) => decimal.Parse(s, NumberStyles.Number, Inv);
    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", Inv);
    private static DateOnly Day(string s) => DateOnly.ParseExact(s, "yyyy-MM-dd", Inv);
    private static string Utc(DateTimeOffset t) => t.UtcDateTime.ToString("O", Inv);
    private static DateTimeOffset Utc(string s) => DateTimeOffset.Parse(s, Inv, DateTimeStyles.AssumeUniversal);
    private static string Dataset(DatasetKind k) => k == DatasetKind.Bank ? "bank" : "costs";
    private static string? Str(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    private const string BankColumns =
        "id, account_profile, currency, transaction_date, value_date, initial_amount, cost, amount_left, description, batch_id, source_row";
    private static StoredBankRow ReadBank(SqliteDataReader r) => new(
        r.GetInt64(0), r.GetString(1), r.GetString(2), Day(r.GetString(3)), Day(r.GetString(4)),
        D(r.GetString(5)), D(r.GetString(6)), D(r.GetString(7)), Str(r, 8), r.GetInt64(9), r.GetInt32(10));

    private const string CostColumns =
        "id, date, description, category, categories2, cost, currency, name1, name2, category_override, categories2_override, batch_id, source_row";
    private static StoredCostRow ReadCost(SqliteDataReader r) => new(
        r.GetInt64(0), Day(r.GetString(1)), r.GetString(2), r.GetString(3), r.GetString(4), D(r.GetString(5)), r.GetString(6),
        r.GetString(7), r.GetString(8), Str(r, 9), Str(r, 10), r.GetInt64(11), r.GetInt32(12));

    // ---- reads ----
    public override IReadOnlyList<StoredBankRow> LoadBank() =>
        Query($"SELECT {BankColumns} FROM bank_transactions WHERE status = 'active' ORDER BY id;", ReadBank);

    public override IReadOnlyList<StoredCostRow> LoadCosts() =>
        Query($"SELECT {CostColumns} FROM cost_records WHERE status = 'active' ORDER BY id;", ReadCost);

    protected override StoredBankRow? FindBank(long id) =>
        Query($"SELECT {BankColumns} FROM bank_transactions WHERE id = $id AND status = 'active';", ReadBank, ("$id", id)).FirstOrDefault();

    protected override StoredCostRow? FindCost(long id) =>
        Query($"SELECT {CostColumns} FROM cost_records WHERE id = $id AND status = 'active';", ReadCost, ("$id", id)).FirstOrDefault();

    public override IReadOnlyList<ImportBatchInfo> ListBatches() => Query(
        "SELECT id, file_name, file_size, imported_utc, account_profile, bank_added, bank_updated, costs_added, costs_updated, rolled_back_utc " +
        "FROM import_batches ORDER BY id DESC;",
        r => new ImportBatchInfo(r.GetInt64(0), r.GetString(1), r.GetInt64(2), Utc(r.GetString(3)), r.GetString(4),
            r.GetInt32(5), r.GetInt32(6), r.GetInt32(7), r.GetInt32(8), Str(r, 9) is { } rb ? Utc(rb) : null));

    public override long GetRevision() =>
        long.Parse(Query("SELECT value FROM app_meta WHERE key = 'history_revision';", r => r.GetString(0)).Single(), Inv);

    protected override void SetRevision(long revision) =>
        Exec("UPDATE app_meta SET value = $v WHERE key = 'history_revision';", ("$v", revision.ToString(Inv)));

    public override RememberedFormat? GetRememberedFormat(DatasetKind kind) => Query(
        "SELECT sheet_name, header_row, columns_json FROM import_formats WHERE dataset = $d;",
        r => new RememberedFormat(kind, r.GetString(0), r.GetInt32(1),
            JsonSerializer.Deserialize<Dictionary<string, int>>(r.GetString(2), Json)!),
        ("$d", Dataset(kind))).FirstOrDefault();

    public override IReadOnlyDictionary<string, string> GetHeaderAliases(DatasetKind kind) =>
        Query("SELECT header, column_key FROM header_aliases WHERE dataset = $d;", r => (r.GetString(0), r.GetString(1)), ("$d", Dataset(kind)))
            .ToDictionary(x => x.Item1, x => x.Item2);

    protected override IReadOnlyList<(DatasetKind Kind, long RecordId, string BeforeJson, string AfterJson)> VersionsOf(long batchId) => Query(
        "SELECT dataset, record_id, before_json, after_json FROM record_versions WHERE batch_id = $b ORDER BY id;",
        r => (r.GetString(0) == "bank" ? DatasetKind.Bank : DatasetKind.Costs, r.GetInt64(1), r.GetString(2), r.GetString(3)),
        ("$b", batchId));

    // ---- accounts ----
    public override IReadOnlyList<AccountProfile> ListAccounts() => SortAccounts(Query(
        "SELECT id, profile_key, name, currency, account_type, account_group, is_default FROM account_profiles;",
        r => new AccountProfile(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3),
            Enum.TryParse<AccountType>(r.GetString(4), out var t) ? t : AccountType.Other, r.GetString(5), r.GetInt64(6) == 1)));

    protected override long InsertAccount(AccountProfile a, DateTimeOffset now) => InsertReturningId(
        "INSERT INTO account_profiles(profile_key, name, currency, account_type, account_group, is_default, created_utc) VALUES ($k, $n, $c, $t, $g, $d, $u)",
        ("$k", a.Key), ("$n", a.Name), ("$c", a.Currency), ("$t", a.Type.ToString()), ("$g", a.Group), ("$d", a.IsDefault ? 1 : 0), ("$u", Utc(now)));

    protected override void WriteAccount(AccountProfile a)
    {
        var n = Exec("UPDATE account_profiles SET name = $n, currency = $c, account_type = $t, account_group = $g, is_default = $d WHERE id = $id;",
            ("$n", a.Name), ("$c", a.Currency), ("$t", a.Type.ToString()), ("$g", a.Group), ("$d", a.IsDefault ? 1 : 0), ("$id", a.Id));
        if (n != 1) throw new InvalidOperationException("Account not found.");
    }

    protected override void DeleteAccount(long id) => Exec("DELETE FROM account_profiles WHERE id = $id;", ("$id", id));

    protected override int CountAccountRows(string key) => Query(
        "SELECT COUNT(*) FROM bank_transactions WHERE account_profile = $k AND status = 'active';", r => r.GetInt32(0), ("$k", key)).Single();

    protected override void LogEdit(string subject, long id, string action, string? beforeJson, string? afterJson, DateTimeOffset now) => Exec(
        "INSERT INTO edit_log(subject, record_id, action, before_json, after_json, changed_utc) VALUES ($s, $r, $a, $b, $af, $t);",
        ("$s", subject), ("$r", id), ("$a", action), ("$b", beforeJson), ("$af", afterJson), ("$t", Utc(now)));

    // ---- Costs management ----
    protected override IReadOnlyList<(long CostId, string Tag)> ReadTags() =>
        Query("SELECT cost_id, tag FROM cost_tags ORDER BY created_utc, rowid;", r => (r.GetInt64(0), r.GetString(1)));

    protected override void WriteTag(long costId, string tag, DateTimeOffset now) => Exec(
        "INSERT INTO cost_tags(cost_id, tag, created_utc) VALUES ($c, $t, $u) ON CONFLICT(cost_id, tag) DO NOTHING;",
        ("$c", costId), ("$t", tag), ("$u", Utc(now)));

    protected override void DeleteTag(long costId, string tag) =>
        Exec("DELETE FROM cost_tags WHERE cost_id = $c AND tag = $t;", ("$c", costId), ("$t", tag)); // column is COLLATE NOCASE

    protected override IReadOnlyList<(long CostId, CostSplit Part)> ReadSplits() => Query(
        "SELECT cost_id, part_no, amount, category, categories2, note FROM cost_splits ORDER BY cost_id, part_no;",
        r => (r.GetInt64(0), new CostSplit(r.GetInt32(1), D(r.GetString(2)), r.GetString(3), r.GetString(4), r.GetString(5))));

    protected override void ReplaceSplits(long costId, IReadOnlyList<CostSplit> parts)
    {
        Exec("DELETE FROM cost_splits WHERE cost_id = $c;", ("$c", costId));
        foreach (var p in parts)
            Exec("INSERT INTO cost_splits(cost_id, part_no, amount, category, categories2, note) VALUES ($c, $n, $a, $c1, $c2, $no);",
                ("$c", costId), ("$n", p.PartNo), ("$a", D(p.Amount)), ("$c1", p.Category), ("$c2", p.Categories2), ("$no", p.Note));
    }

    protected override IReadOnlyList<(string Category, string Categories2)> ReadCreatedCategories() =>
        Query("SELECT category, categories2 FROM categories;", r => (r.GetString(0), r.GetString(1)));

    protected override void WriteCategory(string category, string categories2, DateTimeOffset now) => Exec(
        "INSERT INTO categories(category, categories2, created_utc) VALUES ($c, $c2, $u);", ("$c", category), ("$c2", categories2), ("$u", Utc(now)));

    public override IReadOnlyList<MerchantRule> ListMerchantRules() =>
        Query("SELECT id, pattern, merchant FROM merchant_rules ORDER BY merchant, pattern;", r => new MerchantRule(r.GetInt64(0), r.GetString(1), r.GetString(2)));

    protected override long InsertMerchantRule(string pattern, string merchant, DateTimeOffset now) => InsertReturningId(
        "INSERT INTO merchant_rules(pattern, merchant, created_utc) VALUES ($p, $m, $u)", ("$p", pattern), ("$m", merchant), ("$u", Utc(now)));

    protected override void DeleteMerchantRule(long id) => Exec("DELETE FROM merchant_rules WHERE id = $id;", ("$id", id));

    // ---- reconciliation ----
    public override IReadOnlyList<ReconMatch> ListReconMatches()
    {
        var links = Query("SELECT match_id, dataset, record_id FROM recon_links ORDER BY match_id, dataset, record_id;",
            r => (Match: r.GetInt64(0), Bank: r.GetString(1) == "bank", Id: r.GetInt64(2))).ToLookup(l => l.Match);
        return Query("SELECT id, kind, note, from_suggestion, created_utc, reversed_utc FROM recon_matches ORDER BY id;",
            r => new ReconMatch(r.GetInt64(0), Enum.Parse<ReconKind>(r.GetString(1)), [], [], r.GetString(2), r.GetInt64(3) == 1,
                Utc(r.GetString(4)), Str(r, 5) is { } rv ? Utc(rv) : null))
            .Select(m => m with
            {
                BankIds = links[m.Id].Where(l => l.Bank).Select(l => l.Id).ToList(),
                CostIds = links[m.Id].Where(l => !l.Bank).Select(l => l.Id).ToList(),
            })
            .ToList();
    }

    protected override long InsertReconMatch(ReconMatch m)
    {
        var id = InsertReturningId("INSERT INTO recon_matches(kind, note, from_suggestion, created_utc) VALUES ($k, $n, $s, $t)",
            ("$k", m.Kind.ToString()), ("$n", m.Note), ("$s", m.FromSuggestion ? 1 : 0), ("$t", Utc(m.CreatedUtc)));
        foreach (var (dataset, ids) in new[] { ("bank", m.BankIds), ("costs", m.CostIds) })
            foreach (var rid in ids)
                Exec("INSERT INTO recon_links(match_id, dataset, record_id) VALUES ($m, $d, $r);", ("$m", id), ("$d", dataset), ("$r", rid));
        return id;
    }

    protected override void WriteReconReversed(long id, DateTimeOffset reversedUtc)
    {
        var n = Exec("UPDATE recon_matches SET reversed_utc = $t WHERE id = $id AND reversed_utc IS NULL;", ("$t", Utc(reversedUtc)), ("$id", id));
        if (n != 1) throw new InvalidOperationException("Match not found.");
    }

    // ---- writes ----
    protected override long InsertBatch(ImportBatchInfo b) => InsertReturningId(
        "INSERT INTO import_batches(file_name, file_size, imported_utc, account_profile, bank_added, bank_updated, costs_added, costs_updated) " +
        "VALUES ($f, $s, $t, $p, 0, 0, 0, 0)",
        ("$f", b.FileName), ("$s", b.FileSize), ("$t", Utc(b.ImportedUtc)), ("$p", b.AccountProfile));

    protected override void UpdateBatch(ImportBatchInfo b) => Exec(
        "UPDATE import_batches SET bank_added = $ba, bank_updated = $bu, costs_added = $ca, costs_updated = $cu, rolled_back_utc = $rb WHERE id = $id;",
        ("$ba", b.BankAdded), ("$bu", b.BankUpdated), ("$ca", b.CostsAdded), ("$cu", b.CostsUpdated),
        ("$rb", b.RolledBackUtc is { } t ? Utc(t) : null), ("$id", b.Id));

    protected override long InsertBank(StoredBankRow r, IReadOnlyDictionary<string, string> original) => InsertReturningId(
        "INSERT INTO bank_transactions(account_profile, currency, transaction_date, value_date, initial_amount, cost, amount_left, description, original_json, batch_id, source_row) " +
        "VALUES ($p, $c, $td, $vd, $ia, $co, $al, $de, $oj, $b, $sr)",
        ("$p", r.AccountProfile), ("$c", r.Currency), ("$td", Day(r.TransactionDate)), ("$vd", Day(r.ValueDate)),
        ("$ia", D(r.InitialAmount)), ("$co", D(r.Cost)), ("$al", D(r.AmountLeft)), ("$de", r.Description),
        ("$oj", JsonSerializer.Serialize(original, Json)), ("$b", r.BatchId), ("$sr", r.SourceRow));

    protected override long InsertCost(StoredCostRow r, IReadOnlyDictionary<string, string> original) => InsertReturningId(
        "INSERT INTO cost_records(date, description, category, categories2, cost, currency, name1, name2, category_override, categories2_override, original_json, batch_id, source_row) " +
        "VALUES ($d, $de, $c1, $c2, $co, $cu, $n1, $n2, $o1, $o2, $oj, $b, $sr)",
        ("$d", Day(r.Date)), ("$de", r.Description), ("$c1", r.Category), ("$c2", r.Categories2), ("$co", D(r.Cost)), ("$cu", r.Currency),
        ("$n1", r.Name1), ("$n2", r.Name2), ("$o1", r.CategoryOverride), ("$o2", r.Categories2Override),
        ("$oj", JsonSerializer.Serialize(original, Json)), ("$b", r.BatchId), ("$sr", r.SourceRow));

    protected override void UpdateBank(StoredBankRow r)
    {
        var n = Exec(
            "UPDATE bank_transactions SET transaction_date = $td, value_date = $vd, initial_amount = $ia, cost = $co, amount_left = $al, description = $de " +
            "WHERE id = $id AND status = 'active';",
            ("$td", Day(r.TransactionDate)), ("$vd", Day(r.ValueDate)), ("$ia", D(r.InitialAmount)), ("$co", D(r.Cost)),
            ("$al", D(r.AmountLeft)), ("$de", r.Description), ("$id", r.Id));
        if (n != 1) throw new InvalidOperationException("Bank record not found.");
    }

    protected override void UpdateCost(StoredCostRow r)
    {
        var n = Exec(
            "UPDATE cost_records SET date = $d, description = $de, category = $c1, categories2 = $c2, cost = $co, currency = $cu, " +
            "name1 = $n1, name2 = $n2, category_override = $o1, categories2_override = $o2 WHERE id = $id AND status = 'active';",
            ("$d", Day(r.Date)), ("$de", r.Description), ("$c1", r.Category), ("$c2", r.Categories2), ("$co", D(r.Cost)), ("$cu", r.Currency),
            ("$n1", r.Name1), ("$n2", r.Name2), ("$o1", r.CategoryOverride), ("$o2", r.Categories2Override), ("$id", r.Id));
        if (n != 1) throw new InvalidOperationException("Costs record not found.");
    }

    protected override void AddVersion(long? batchId, DatasetKind kind, long recordId, string beforeJson, string afterJson, string reason, DateTimeOffset now) => Exec(
        "INSERT INTO record_versions(batch_id, dataset, record_id, before_json, after_json, reason, changed_utc) VALUES ($b, $d, $r, $bj, $aj, $re, $t);",
        ("$b", batchId), ("$d", Dataset(kind)), ("$r", recordId), ("$bj", beforeJson), ("$aj", afterJson), ("$re", reason), ("$t", Utc(now)));

    protected override int MarkRowsRolledBack(long batchId) =>
        Exec("UPDATE bank_transactions SET status = 'rolled_back' WHERE batch_id = $b AND status = 'active';", ("$b", batchId)) +
        Exec("UPDATE cost_records SET status = 'rolled_back' WHERE batch_id = $b AND status = 'active';", ("$b", batchId));

    protected override void SaveFormat(RememberedFormat f, DateTimeOffset now) => Exec(
        "INSERT INTO import_formats(dataset, sheet_name, header_row, columns_json, saved_utc) VALUES ($d, $s, $h, $c, $t) " +
        "ON CONFLICT(dataset) DO UPDATE SET sheet_name = excluded.sheet_name, header_row = excluded.header_row, columns_json = excluded.columns_json, saved_utc = excluded.saved_utc;",
        ("$d", Dataset(f.Kind)), ("$s", f.SheetName), ("$h", f.HeaderRowNumber), ("$c", JsonSerializer.Serialize(f.ColumnIndexes, Json)), ("$t", Utc(now)));

    protected override void WriteHeaderAlias(DatasetKind kind, string normalizedHeader, string columnKey, DateTimeOffset now) => Exec(
        "INSERT INTO header_aliases(dataset, header, column_key, saved_utc) VALUES ($d, $h, $k, $t) " +
        "ON CONFLICT(dataset, header) DO UPDATE SET column_key = excluded.column_key, saved_utc = excluded.saved_utc;",
        ("$d", Dataset(kind)), ("$h", normalizedHeader), ("$k", columnKey), ("$t", Utc(now)));
}
