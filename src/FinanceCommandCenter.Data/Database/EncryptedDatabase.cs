using FinanceCommandCenter.Core.Security;
using Microsoft.Data.Sqlite;

namespace FinanceCommandCenter.Data.Database;

/// <summary>
/// Opens the SQLite database encrypted with SQLite3 Multiple Ciphers (cipher: ChaCha20-Poly1305, D15).
/// The whole file (including table names) is encrypted; Poly1305 detects tampering per page.
/// </summary>
public static class EncryptedDatabase
{
    public const string Cipher = "chacha20";
    public const string CipherDisplayName = "ChaCha20-Poly1305 (SQLite3 Multiple Ciphers)";

    /// <summary>
    /// Opens (or creates) the database with a raw 256-bit key, verifies the key, and applies schema migrations.
    /// Throws <see cref="WrongDatabaseKeyException"/> if the key does not match the file.
    /// </summary>
    public static SqliteConnection Open(string path, ReadOnlySpan<byte> key, bool createIfMissing, DateTimeOffset now) =>
        Open(path, key, createIfMissing, now, migrateUpTo: null);

    /// <summary>Tests only: stop migrating at an older schema version, to test upgrades of existing databases.</summary>
    internal static SqliteConnection Open(string path, ReadOnlySpan<byte> key, bool createIfMissing, DateTimeOffset now, int? migrateUpTo)
    {
        if (key.Length != 32) throw new ArgumentException("The database key must be 256 bits.", nameof(key));
        if (!createIfMissing && !File.Exists(path)) throw new FileNotFoundException("Database file not found.", path);

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = createIfMissing ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadWrite,
            // No pooling: when the app locks, the connection (and its key) is really closed.
            Pooling = false,
        };

        var connection = new SqliteConnection(builder.ToString());
        try
        {
            connection.Open();
            // The cipher and key must be set before anything else touches the file.
            Pragma(connection, $"PRAGMA cipher = '{Cipher}';");
            Pragma(connection, $"PRAGMA hexkey = '{Convert.ToHexString(key)}';");

            try
            {
                // Reading the schema forces decryption of page 1; a wrong key fails here.
                Pragma(connection, "SELECT count(*) FROM sqlite_master;");
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 26 /* SQLITE_NOTADB */)
            {
                throw new WrongDatabaseKeyException(ex);
            }

            Pragma(connection, "PRAGMA journal_mode = WAL;");
            Pragma(connection, "PRAGMA foreign_keys = ON;");
            Pragma(connection, "PRAGMA secure_delete = ON;");
            Pragma(connection, "PRAGMA temp_store = MEMORY;"); // never spill temporary data to unencrypted temp files
            SchemaMigrations.Apply(connection, now, migrateUpTo);
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>Version of the SQLite3 Multiple Ciphers library actually loaded (proves the encrypting build is in use).</summary>
    public static string GetEncryptionLibraryVersion(SqliteConnection connection)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT sqlite3mc_version();";
        return Convert.ToString(cmd.ExecuteScalar()) ?? "unknown";
    }

    private static void Pragma(SqliteConnection connection, string sql)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteScalar();
    }
}
