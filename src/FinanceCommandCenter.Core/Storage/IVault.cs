namespace FinanceCommandCenter.Core.Storage;

/// <summary>What the app finds in its data folder at start-up.</summary>
public enum VaultState
{
    /// <summary>No vault and no database: first run, show setup.</summary>
    NotCreated,
    /// <summary>Vault and database present: show unlock.</summary>
    Ready,
    /// <summary>Database exists but the vault (wrapped key) file is missing. Data cannot be opened.</summary>
    KeyFileMissing,
    /// <summary>Vault exists but the database file is missing.</summary>
    DatabaseMissing,
}

/// <summary>Creates and unlocks the encrypted store. ViewModels depend only on this interface.</summary>
public interface IVault
{
    string DataDirectory { get; }
    VaultState GetState();

    /// <summary>First-time setup. Refuses to run unless the state is <see cref="VaultState.NotCreated"/>.</summary>
    Task<IUnlockedSession> CreateAsync(string password, CancellationToken cancellationToken = default);

    /// <summary>Throws <see cref="Security.IncorrectPasswordException"/> on a wrong password.</summary>
    Task<IUnlockedSession> UnlockAsync(string password, CancellationToken cancellationToken = default);
}

/// <summary>An open, decrypted database. Dispose (lock) to close it and wipe the key from memory.</summary>
public interface IUnlockedSession : IDisposable
{
    DatabaseInfo GetInfo();

    /// <summary>The import history (Phase 3). Only usable while the session is open.</summary>
    History.IHistoryStore History { get; }
}

/// <summary>Non-sensitive facts shown on the Settings and Security page.</summary>
public sealed record DatabaseInfo(
    string DatabasePath,
    string Cipher,
    string EncryptionLibraryVersion,
    int SchemaVersion,
    DateTimeOffset CreatedUtc,
    string KeyDerivation);
