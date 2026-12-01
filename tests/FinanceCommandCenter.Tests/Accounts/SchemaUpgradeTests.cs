using System.Security.Cryptography;
using FinanceCommandCenter.Core.History;
using FinanceCommandCenter.Data.Database;
using FinanceCommandCenter.Data.History;
using static FinanceCommandCenter.Tests.History.HistoryWorkbooks;

namespace FinanceCommandCenter.Tests.Accounts;

public class SchemaUpgradeTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_phase_3_database_with_history_upgrades_to_the_latest_schema_and_keeps_every_row()
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.Path, "t.db");
        var key = RandomNumberGenerator.GetBytes(32);
        using (var v2 = EncryptedDatabase.Open(path, key, true, Now, migrateUpTo: 2))
        {
            Assert.Equal(2, SchemaMigrations.GetUserVersion(v2));
            using var cmd = v2.CreateCommand();
            cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE name = 'account_profiles';";
            Assert.Equal(0L, cmd.ExecuteScalar());
            // Phase 3 store code wrote rows under the key "Main account".
            cmd.CommandText = """
                INSERT INTO import_batches(file_name, file_size, imported_utc, account_profile, bank_added, bank_updated, costs_added, costs_updated)
                VALUES ('old.xlsx', 1, '2026-11-01T00:00:00Z', 'Main account', 1, 0, 0, 0);
                INSERT INTO bank_transactions(account_profile, currency, transaction_date, value_date, initial_amount, cost, amount_left, original_json, batch_id, source_row)
                VALUES ('Main account', 'EUR', '2026-10-01', '2026-10-01', '10.00', '-1.50', '8.50', '{}', 1, 2);
                """;
            cmd.ExecuteNonQuery();
        }

        using var v3 = EncryptedDatabase.Open(path, key, false, Now);
        Assert.Equal(SchemaMigrations.LatestVersion, SchemaMigrations.GetUserVersion(v3));
        var store = new SqliteHistoryStore(() => v3);
        var main = Assert.Single(store.ListAccounts());
        Assert.True(main.IsDefault);
        Assert.Equal(8.50m, Assert.Single(store.LoadBank()).AmountLeft);
        // The old row still matches when the same workbook is checked again.
        Assert.Equal(1, Core.Accounts.AccountBalances.Calculate(main, store.LoadBank()).Transactions);
        Assert.Equal(0, store.GetRevision());
    }

    [Fact]
    public void A_phase_4_database_upgrades_to_schema_4_with_an_empty_match_history()
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.Path, "t.db");
        var key = RandomNumberGenerator.GetBytes(32);
        using (var v3 = EncryptedDatabase.Open(path, key, true, Now, migrateUpTo: 3))
            Assert.Equal(3, SchemaMigrations.GetUserVersion(v3));
        using var v4 = EncryptedDatabase.Open(path, key, false, Now);
        Assert.Equal(4, SchemaMigrations.GetUserVersion(v4));
        Assert.Empty(new SqliteHistoryStore(() => v4).ListReconMatches());
    }
}
