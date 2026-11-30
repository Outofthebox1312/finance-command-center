using FinanceCommandCenter.Core.Security;
using FinanceCommandCenter.Core.Storage;

namespace FinanceCommandCenter.Presentation.Demo;

/// <summary>
/// In-memory stand-in for the encrypted store, used ONLY by the online browser demo (D35).
/// Nothing is saved or encrypted; it exists so the screens can be tried with made-up data.
/// The same password rules apply, so setup and unlock behave like the real app.
/// </summary>
public sealed class DemoVault(TimeProvider? time = null) : IVault
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private string? _password;
    private DateTimeOffset _createdUtc;
    private readonly InMemoryHistoryStore _history = new(); // survives lock/unlock, gone when the page closes

    public string DataDirectory => "Browser memory (demo; nothing is saved)";

    public VaultState GetState() => _password is null ? VaultState.NotCreated : VaultState.Ready;

    public async Task<IUnlockedSession> CreateAsync(string password, CancellationToken cancellationToken = default)
    {
        if (GetState() != VaultState.NotCreated)
            throw new InvalidOperationException("The demo store already exists.");
        var check = PasswordPolicy.Check(password);
        if (!check.IsAcceptable) throw new ArgumentException(check.Problem, nameof(password));

        await Task.Delay(150, cancellationToken); // feel of real key derivation
        _password = password;
        _createdUtc = _time.GetUtcNow();
        return new Session(_createdUtc, _history);
    }

    public async Task<IUnlockedSession> UnlockAsync(string password, CancellationToken cancellationToken = default)
    {
        if (GetState() != VaultState.Ready)
            throw new InvalidOperationException("The demo store has not been created.");
        await Task.Delay(150, cancellationToken);
        if (!string.Equals(password, _password, StringComparison.Ordinal))
            throw new IncorrectPasswordException();
        return new Session(_createdUtc, _history);
    }

    private sealed class Session(DateTimeOffset createdUtc, InMemoryHistoryStore history) : IUnlockedSession
    {
        private bool _disposed;

        public Core.History.IHistoryStore History
        {
            get
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return history;
            }
        }

        public DatabaseInfo GetInfo()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return new DatabaseInfo(
                "Browser memory (demo; nothing is saved)",
                "None in the demo: the installed app uses ChaCha20-Poly1305",
                "Not used in the demo",
                2,
                createdUtc,
                "Demo only: the installed app uses Argon2id + AES-256-GCM");
        }

        public void Dispose() => _disposed = true;
    }
}
