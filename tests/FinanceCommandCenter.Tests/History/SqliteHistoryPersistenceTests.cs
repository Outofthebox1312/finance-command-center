using System.Security.Cryptography;
using System.Text;
using FinanceCommandCenter.Core.History;
using FinanceCommandCenter.Data.Database;
using FinanceCommandCenter.Data.History;
using Microsoft.Data.Sqlite;
using static FinanceCommandCenter.Tests.History.HistoryWorkbooks;

namespace FinanceCommandCenter.Tests.History;

public class SqliteHistoryPersistenceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task History_survives_locking_and_unlocking()
    {
        using var dir = new TempDirectory();
        using (var session = await TestSupport.NewVault(dir).CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken))
            session.History.ApplyImport(HistoryMatcher.Plan(Preview(ThreeBank, ThreeCosts), session.History), Now);

        using var reopened = await TestSupport.NewVault(dir).UnlockAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken);
        Assert.Equal((3, 3, 1), (reopened.History.GetCounts().BankRows, reopened.History.GetCounts().CostRows, reopened.History.GetCounts().Batches));
        Assert.Equal(2154.90m, reopened.History.LoadBank()[2].AmountLeft);
    }

    [Fact]
    public void A_failure_part_way_through_an_import_saves_nothing()
    {
        using var dir = new TempDirectory();
        using var conn = EncryptedDatabase.Open(Path.Combine(dir.Path, "t.db"), RandomNumberGenerator.GetBytes(32), true, Now);
        var store = new SqliteHistoryStore(() => conn);
        // Bank rows are written first; make the first Costs insert fail.
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "CREATE TRIGGER fail_costs BEFORE INSERT ON cost_records BEGIN SELECT RAISE(ABORT, 'simulated failure'); END;";
            cmd.ExecuteNonQuery();
        }

        Assert.Throws<SqliteException>(() => store.ApplyImport(HistoryMatcher.Plan(Preview(ThreeBank, ThreeCosts), store), Now));
        Assert.Equal((0, 0, 0), (store.GetCounts().BankRows, store.GetCounts().CostRows, store.ListBatches().Count));
        Assert.Equal(0, store.GetRevision());
        Assert.Null(store.GetRememberedFormat(Core.Import.DatasetKind.Bank));
    }

    [Fact]
    public async Task Imported_text_is_not_readable_in_the_database_files()
    {
        using var dir = new TempDirectory();
        const string marker = "ZQXJ-synthetic-description";
        using (var session = await TestSupport.NewVault(dir).CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken))
        {
            var bank = new[] { ThreeBank[0] with { Description = marker } };
            session.History.ApplyImport(HistoryMatcher.Plan(Preview(bank, [new C("03-09-2026", marker, 1.00m)]), session.History), Now);
        }

        foreach (var file in Directory.EnumerateFiles(dir.Path))
        {
            var text = Encoding.ASCII.GetString(await File.ReadAllBytesAsync(file, TestContext.Current.CancellationToken));
            Assert.DoesNotContain(marker, text);
            Assert.DoesNotContain("bank_transactions", text);
        }
    }
}
