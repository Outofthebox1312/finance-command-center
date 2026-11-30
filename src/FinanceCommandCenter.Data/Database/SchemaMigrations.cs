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
        // Phase 3: history database. Money is stored as exact decimal TEXT (invariant culture), dates as yyyy-MM-dd.
        // Rows are never deleted: a rollback sets status = 'rolled_back'.
        (2, """
            CREATE TABLE import_batches (
                id               INTEGER PRIMARY KEY AUTOINCREMENT,
                file_name        TEXT NOT NULL,
                file_size        INTEGER NOT NULL,
                imported_utc     TEXT NOT NULL,
                account_profile  TEXT NOT NULL,
                bank_added       INTEGER NOT NULL,
                bank_updated     INTEGER NOT NULL,
                costs_added      INTEGER NOT NULL,
                costs_updated    INTEGER NOT NULL,
                rolled_back_utc  TEXT
            ) STRICT;

            CREATE TABLE bank_transactions (
                id               INTEGER PRIMARY KEY AUTOINCREMENT,
                account_profile  TEXT NOT NULL,
                currency         TEXT NOT NULL,
                transaction_date TEXT NOT NULL,
                value_date       TEXT NOT NULL,
                initial_amount   TEXT NOT NULL,
                cost             TEXT NOT NULL,
                amount_left      TEXT NOT NULL,
                description      TEXT,
                original_json    TEXT NOT NULL,
                batch_id         INTEGER NOT NULL REFERENCES import_batches(id),
                source_row       INTEGER NOT NULL,
                status           TEXT NOT NULL DEFAULT 'active' CHECK (status IN ('active', 'rolled_back'))
            ) STRICT;
            CREATE INDEX ix_bank_date ON bank_transactions(transaction_date);

            CREATE TABLE cost_records (
                id                   INTEGER PRIMARY KEY AUTOINCREMENT,
                date                 TEXT NOT NULL,
                description          TEXT NOT NULL,
                category             TEXT NOT NULL,
                categories2          TEXT NOT NULL,
                cost                 TEXT NOT NULL,
                currency             TEXT NOT NULL,
                name1                TEXT NOT NULL,
                name2                TEXT NOT NULL,
                category_override    TEXT,
                categories2_override TEXT,
                original_json        TEXT NOT NULL,
                batch_id             INTEGER NOT NULL REFERENCES import_batches(id),
                source_row           INTEGER NOT NULL,
                status               TEXT NOT NULL DEFAULT 'active' CHECK (status IN ('active', 'rolled_back'))
            ) STRICT;
            CREATE INDEX ix_cost_date ON cost_records(date);

            -- Every change an import made to an existing row: the full row before and after (for rollback).
            CREATE TABLE record_versions (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                batch_id    INTEGER REFERENCES import_batches(id),
                dataset     TEXT NOT NULL CHECK (dataset IN ('bank', 'costs')),
                record_id   INTEGER NOT NULL,
                before_json TEXT NOT NULL,
                after_json  TEXT NOT NULL,
                reason      TEXT NOT NULL,
                changed_utc TEXT NOT NULL
            ) STRICT;

            CREATE TABLE header_aliases (
                dataset     TEXT NOT NULL,
                header      TEXT NOT NULL,
                column_key  TEXT NOT NULL,
                saved_utc   TEXT NOT NULL,
                PRIMARY KEY (dataset, header)
            ) STRICT;

            CREATE TABLE import_formats (
                dataset      TEXT PRIMARY KEY NOT NULL,
                sheet_name   TEXT NOT NULL,
                header_row   INTEGER NOT NULL,
                columns_json TEXT NOT NULL,
                saved_utc    TEXT NOT NULL
            ) STRICT;

            INSERT INTO app_meta(key, value) VALUES ('history_revision', '0');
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
