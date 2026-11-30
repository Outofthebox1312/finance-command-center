using FinanceCommandCenter.Core.Security;
using FinanceCommandCenter.Core.Storage;
using FinanceCommandCenter.Data.Database;
using FinanceCommandCenter.Data.History;
using FinanceCommandCenter.Data.Security;
using Microsoft.Data.Sqlite;

namespace FinanceCommandCenter.Data;

/// <summary>
/// The app's encrypted store in one folder:
/// <c>vault.key.json</c> (password-wrapped database key) and <c>finance.db</c> (encrypted database).
/// </summary>
public sealed class LocalVault : IVault
{
    public const string VaultFileName = "vault.key.json";
    public const string DatabaseFileName = "finance.db";

    private readonly KeyWrapper _wrapper;
    private readonly KdfParameters _newVaultParameters;
    private readonly TimeProvider _time;

    public LocalVault(string dataDirectory, KdfParameters? newVaultParameters = null, IKeyDerivation? kdf = null, TimeProvider? time = null)
    {
        DataDirectory = dataDirectory;
        _newVaultParameters = newVaultParameters ?? KdfParameters.Default;
        _wrapper = new KeyWrapper(kdf ?? new Argon2idKeyDerivation());
        _time = time ?? TimeProvider.System;
    }

    public string DataDirectory { get; }
    public string VaultPath => Path.Combine(DataDirectory, VaultFileName);
    public string DatabasePath => Path.Combine(DataDirectory, DatabaseFileName);

    public VaultState GetState() => (File.Exists(VaultPath), File.Exists(DatabasePath)) switch
    {
        (false, false) => VaultState.NotCreated,
        (true, true) => VaultState.Ready,
        (false, true) => VaultState.KeyFileMissing,
        (true, false) => VaultState.DatabaseMissing,
    };

    public Task<IUnlockedSession> CreateAsync(string password, CancellationToken cancellationToken = default) =>
        Task.Run<IUnlockedSession>(() =>
        {
            if (GetState() != VaultState.NotCreated)
                throw new InvalidOperationException("A vault or database already exists here. Setup will not overwrite it.");

            Directory.CreateDirectory(DataDirectory);
            var now = _time.GetUtcNow();
            var (envelope, dbKey) = _wrapper.CreateNew(password, _newVaultParameters, now);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Vault first: a database without its key file could never be opened.
                KeyEnvelopeFile.Write(VaultPath, envelope);
                var connection = EncryptedDatabase.Open(DatabasePath, dbKey.Span, createIfMissing: true, now);
                return new Session(connection, dbKey, DatabasePath, envelope);
            }
            catch
            {
                dbKey.Dispose();
                throw;
            }
        }, cancellationToken);

    public Task<IUnlockedSession> UnlockAsync(string password, CancellationToken cancellationToken = default) =>
        Task.Run<IUnlockedSession>(() =>
        {
            var state = GetState();
            if (state != VaultState.Ready)
                throw new InvalidOperationException($"The store cannot be unlocked: {state}.");

            var envelope = KeyEnvelopeFile.Read(VaultPath);
            var dbKey = _wrapper.Unwrap(password, envelope); // throws IncorrectPasswordException
            try
            {
                var connection = EncryptedDatabase.Open(DatabasePath, dbKey.Span, createIfMissing: false, _time.GetUtcNow());
                return new Session(connection, dbKey, DatabasePath, envelope);
            }
            catch
            {
                dbKey.Dispose();
                throw;
            }
        }, cancellationToken);

    /// <summary>Re-wraps the same database key under a new password. The database itself is unchanged.</summary>
    public Task ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            var envelope = KeyEnvelopeFile.Read(VaultPath);
            var updated = _wrapper.ChangePassword(currentPassword, newPassword, envelope, _newVaultParameters, _time.GetUtcNow());
            KeyEnvelopeFile.Write(VaultPath, updated);
        }, cancellationToken);

    private sealed class Session : IUnlockedSession
    {
        private readonly SqliteConnection connection;
        private readonly SensitiveBytes key;
        private readonly string path;
        private readonly KeyEnvelope envelope;
        private bool _disposed;

        public Session(SqliteConnection connection, SensitiveBytes key, string path, KeyEnvelope envelope)
        {
            this.connection = connection;
            this.key = key;
            this.path = path;
            this.envelope = envelope;
            History = new SqliteHistoryStore(() => Connection);
        }

        public Core.History.IHistoryStore History { get; }

        public SqliteConnection Connection
        {
            get
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return connection;
            }
        }

        public DatabaseInfo GetInfo()
        {
            using var cmd = Connection.CreateCommand();
            cmd.CommandText = "SELECT value FROM app_meta WHERE key = 'created_utc';";
            var created = DateTimeOffset.Parse((string)cmd.ExecuteScalar()!, System.Globalization.CultureInfo.InvariantCulture);
            var kdf = envelope.Kdf;
            return new DatabaseInfo(
                path,
                EncryptedDatabase.CipherDisplayName,
                EncryptedDatabase.GetEncryptionLibraryVersion(Connection),
                SchemaMigrations.GetUserVersion(Connection),
                created,
                $"Argon2id ({kdf.MemoryKiB / 1024} MiB, {kdf.Iterations} passes) + AES-256-GCM key wrap");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            connection.Dispose();
            key.Dispose();
        }
    }
}
