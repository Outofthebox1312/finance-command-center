using System.Security.Cryptography;
using System.Text;
using FinanceCommandCenter.Core.Security;
using FinanceCommandCenter.Data.Database;
using Microsoft.Data.Sqlite;

namespace FinanceCommandCenter.Tests.Data;

public class EncryptedDatabaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private const string SyntheticMarker = "SYNTHETIC-MARKER-Groceries-Albert-Heijn-12345";

    [Fact]
    public void Database_file_is_encrypted_and_contains_no_readable_text()
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.Path, "test.db");
        var key = RandomNumberGenerator.GetBytes(32);

        using (var conn = EncryptedDatabase.Open(path, key, createIfMissing: true, Now))
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO app_meta(key, value) VALUES ('marker', $v);";
            cmd.Parameters.AddWithValue("$v", SyntheticMarker);
            cmd.ExecuteNonQuery();
            AssertNoPlaintext(dir.Path); // includes the WAL file while still open
        }

        var bytes = File.ReadAllBytes(path);
        Assert.False(Encoding.ASCII.GetString(bytes, 0, 16).StartsWith("SQLite format 3"), "A plain SQLite header means the file is not encrypted.");
        AssertNoPlaintext(dir.Path);
    }

    [Fact]
    public void Data_survives_close_and_reopen_with_the_same_key()
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.Path, "test.db");
        var key = RandomNumberGenerator.GetBytes(32);
        using (var conn = EncryptedDatabase.Open(path, key, true, Now))
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO app_meta(key, value) VALUES ('k', 'v');";
            cmd.ExecuteNonQuery();
        }
        using (var conn = EncryptedDatabase.Open(path, key, false, Now))
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT value FROM app_meta WHERE key = 'k';";
            Assert.Equal("v", cmd.ExecuteScalar());
        }
    }

    [Fact]
    public void Wrong_key_cannot_open_the_database()
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.Path, "test.db");
        using (EncryptedDatabase.Open(path, RandomNumberGenerator.GetBytes(32), true, Now)) { }
        Assert.Throws<WrongDatabaseKeyException>(() => EncryptedDatabase.Open(path, RandomNumberGenerator.GetBytes(32), false, Now));
    }

    [Fact]
    public void Plain_sqlite_without_a_key_cannot_read_the_file()
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.Path, "test.db");
        using (EncryptedDatabase.Open(path, RandomNumberGenerator.GetBytes(32), true, Now)) { }

        using var plain = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
        plain.Open();
        using var cmd = plain.CreateCommand();
        cmd.CommandText = "SELECT count(*) FROM sqlite_master;";
        var ex = Assert.Throws<SqliteException>(() => cmd.ExecuteScalar());
        Assert.Equal(26, ex.SqliteErrorCode); // SQLITE_NOTADB
    }

    [Fact]
    public void Uses_sqlite3_multiple_ciphers_and_creates_the_latest_schema_version()
    {
        using var dir = new TempDirectory();
        using var conn = EncryptedDatabase.Open(Path.Combine(dir.Path, "t.db"), RandomNumberGenerator.GetBytes(32), true, Now);
        Assert.StartsWith("SQLite3 Multiple Ciphers", EncryptedDatabase.GetEncryptionLibraryVersion(conn));
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        Assert.Equal(4L, cmd.ExecuteScalar());
        cmd.CommandText = "PRAGMA cipher;";
        Assert.Equal("chacha20", cmd.ExecuteScalar());
    }

    [Fact]
    public void Rejects_keys_that_are_not_256_bits()
    {
        using var dir = new TempDirectory();
        Assert.Throws<ArgumentException>(() => EncryptedDatabase.Open(Path.Combine(dir.Path, "t.db"), new byte[16], true, Now));
    }

    private static void AssertNoPlaintext(string directory)
    {
        foreach (var file in Directory.EnumerateFiles(directory))
        {
            byte[] content;
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var ms = new MemoryStream()) { fs.CopyTo(ms); content = ms.ToArray(); }
            var text = Encoding.ASCII.GetString(content);
            Assert.DoesNotContain(SyntheticMarker, text);
            Assert.DoesNotContain("app_meta", text);
        }
    }
}
