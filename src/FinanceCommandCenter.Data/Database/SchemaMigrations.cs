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
        // Phase 4: account profiles and Costs management. Existing bank rows keep their account key
        // ("Main account", D44), which becomes the default account.
        (3, """
            CREATE TABLE account_profiles (
                id            INTEGER PRIMARY KEY AUTOINCREMENT,
                profile_key   TEXT NOT NULL UNIQUE,
                name          TEXT NOT NULL,
                currency      TEXT NOT NULL,
                account_type  TEXT NOT NULL,
                account_group TEXT NOT NULL,
                is_default    INTEGER NOT NULL CHECK (is_default IN (0, 1)),
                created_utc   TEXT NOT NULL
            ) STRICT;
            INSERT INTO account_profiles(profile_key, name, currency, account_type, account_group, is_default, created_utc)
                VALUES ('Main account', 'Main account', 'EUR', 'Current', '', 1, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'));
            -- Any other account key already in the history gets its own profile.
            INSERT INTO account_profiles(profile_key, name, currency, account_type, account_group, is_default, created_utc)
                SELECT account_profile, account_profile, MIN(currency), 'Current', '', 0, strftime('%Y-%m-%dT%H:%M:%fZ', 'now')
                FROM bank_transactions WHERE account_profile <> 'Main account' GROUP BY account_profile;

            -- Categories created in the app (categories in use also come from the imported rows).
            CREATE TABLE categories (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                category    TEXT NOT NULL,
                categories2 TEXT NOT NULL,
                created_utc TEXT NOT NULL,
                UNIQUE (category, categories2)
            ) STRICT;

            CREATE TABLE cost_tags (
                cost_id     INTEGER NOT NULL REFERENCES cost_records(id),
                tag         TEXT NOT NULL COLLATE NOCASE,
                created_utc TEXT NOT NULL,
                PRIMARY KEY (cost_id, tag)
            ) STRICT;

            -- A split divides one purchase into parts; the parts always add up exactly to its Cost.
            CREATE TABLE cost_splits (
                cost_id     INTEGER NOT NULL REFERENCES cost_records(id),
                part_no     INTEGER NOT NULL,
                amount      TEXT NOT NULL,
                category    TEXT NOT NULL,
                categories2 TEXT NOT NULL,
                note        TEXT NOT NULL,
                PRIMARY KEY (cost_id, part_no)
            ) STRICT;

            -- Merchant normalisation: a description containing the pattern belongs to the merchant.
            CREATE TABLE merchant_rules (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                pattern     TEXT NOT NULL UNIQUE COLLATE NOCASE,
                merchant    TEXT NOT NULL,
                created_utc TEXT NOT NULL
            ) STRICT;

            -- Audit trail of edits made in the app.
            CREATE TABLE edit_log (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                subject     TEXT NOT NULL,
                record_id   INTEGER NOT NULL,
                action      TEXT NOT NULL,
                before_json TEXT,
                after_json  TEXT,
                changed_utc TEXT NOT NULL
            ) STRICT;
            """),
        // Phase 5: reconciliation decisions (SPEC §14). Imported rows are never changed; a decision is undone
        // by setting reversed_utc, so the match history is complete.
        (4, """
            CREATE TABLE recon_matches (
                id              INTEGER PRIMARY KEY AUTOINCREMENT,
                kind            TEXT NOT NULL,
                note            TEXT NOT NULL,
                from_suggestion INTEGER NOT NULL CHECK (from_suggestion IN (0, 1)),
                created_utc     TEXT NOT NULL,
                reversed_utc    TEXT
            ) STRICT;
            CREATE TABLE recon_links (
                match_id  INTEGER NOT NULL REFERENCES recon_matches(id),
                dataset   TEXT NOT NULL CHECK (dataset IN ('bank', 'costs')),
                record_id INTEGER NOT NULL,
                PRIMARY KEY (match_id, dataset, record_id)
            ) STRICT;
            CREATE INDEX recon_links_record ON recon_links(dataset, record_id);
            """),
    ];

    public static int LatestVersion => Steps[^1].Version;

    public static void Apply(SqliteConnection connection, DateTimeOffset now, int? upTo = null)
    {
        var current = GetUserVersion(connection);
        if (current > LatestVersion)
            throw new InvalidOperationException(
                $"This database was created by a newer version of the app (schema {current}). Please update the app.");

        foreach (var (version, sql) in Steps.Where(s => s.Version > current && s.Version <= (upTo ?? LatestVersion)))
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
