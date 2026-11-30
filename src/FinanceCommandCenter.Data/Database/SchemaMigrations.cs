using Microsoft.Data.Sqlite;

namespace FinanceCommandCenter.Data.Database;

/// <summary>
/// Ordered database schema changes. Each step runs once, inside a transaction, and bumps
/// PRAGMA user_version. Never edit a released step: add a new one.
/// </summary>
internal static class SchemaMigrations
{
    private static readonly (int Version, string Sql)[] Steps =
    [
        (1, """
            CREATE TABLE app_meta (
                key   TEXT PRIMARY KEY NOT NULL,
                value TEXT NOT NULL
            ) STRICT;
            """),
    ];

    public static int LatestVersion => Steps[^1].Version;

    public static void Apply(SqliteConnection connection, DateTimeOffset now)
    {
        var current = GetUserVersion(connection);
        if (current > LatestVersion)
            throw new InvalidOperationException(
                $"This database was created by a newer version of the app (schema {current}). Please update the app.");

        foreach (var (version, sql) in Steps.Where(s => s.Version > current))
        {
            using var tx = connection.BeginTransaction();
            Execute(connection, tx, sql);
            if (version == 1)
            {
                Execute(connection, tx,
                    "INSERT INTO app_meta(key, value) VALUES ('created_utc', $now);",
                    ("$now", now.UtcDateTime.ToString("O")));
            }
            Execute(connection, tx, $"PRAGMA user_version = {version};");
            tx.Commit();
        }
    }

    public static int GetUserVersion(SqliteConnection connection)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static void Execute(SqliteConnection connection, SqliteTransaction tx, string sql, params (string Name, object Value)[] parameters)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value);
        cmd.ExecuteNonQuery();
    }
}
