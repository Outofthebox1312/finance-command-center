using System.Security.Cryptography;

namespace FinanceCommandCenter.Core.Security;

/// <summary>
/// Creates, unwraps and re-wraps the random 256-bit database key (D3).
/// Key-encryption key = Argon2id(password, random salt); wrapping = AES-256-GCM with a random nonce.
/// </summary>
public sealed class KeyWrapper(IKeyDerivation kdf)
{
    public const int DatabaseKeyLength = 32; // 256 bits
    private const int KekLength = 32;
    private const int NonceLength = 12;
    private const int TagLength = 16;

    /// <summary>Generates a new random database key and wraps it with <paramref name="password"/>.</summary>
    public (KeyEnvelope Envelope, SensitiveBytes DatabaseKey) CreateNew(string password, KdfParameters parameters, DateTimeOffset now)
    {
        EnsurePasswordAcceptable(password);
        var dbKey = new SensitiveBytes(DatabaseKeyLength);
        try
        {
            RandomNumberGenerator.Fill(dbKey.Span);
            var envelope = Wrap(dbKey.Span, password, parameters, now, passwordChangedUtc: null);
            return (envelope, dbKey);
        }
        catch
        {
            dbKey.Dispose();
            throw;
        }
    }

    /// <summary>Returns the database key, or throws <see cref="IncorrectPasswordException"/>.</summary>
    public SensitiveBytes Unwrap(string password, KeyEnvelope envelope)
    {
        if (envelope.FormatVersion != KeyEnvelope.CurrentFormatVersion)
            throw new NotSupportedException($"Unsupported vault format version {envelope.FormatVersion}.");
        if (envelope.WrapAlgorithm != KeyEnvelope.AesGcm256)
            throw new NotSupportedException($"Unsupported key wrapping '{envelope.WrapAlgorithm}'.");
        ValidateParameters(envelope.Kdf);

        var salt = Convert.FromBase64String(envelope.SaltBase64);
        var nonce = Convert.FromBase64String(envelope.NonceBase64);
        var ciphertext = Convert.FromBase64String(envelope.CiphertextBase64);
        var tag = Convert.FromBase64String(envelope.TagBase64);
        if (salt.Length != kdf.SaltLength || nonce.Length != NonceLength || tag.Length != TagLength || ciphertext.Length != DatabaseKeyLength)
            throw new InvalidDataException("The vault file is damaged.");

        using var kek = new SensitiveBytes(KekLength);
        kdf.DeriveKey(password ?? string.Empty, salt, envelope.Kdf, kek.Span);

        var dbKey = new SensitiveBytes(DatabaseKeyLength);
        try
        {
            using var aes = new AesGcm(kek.Span, TagLength);
            aes.Decrypt(nonce, ciphertext, tag, dbKey.Span, envelope.AssociatedData());
            return dbKey;
        }
        catch (AuthenticationTagMismatchException)
        {
            dbKey.Dispose();
            throw new IncorrectPasswordException();
        }
        catch
        {
            dbKey.Dispose();
            throw;
        }
    }

    /// <summary>Changes the password: same database key, new salt, nonce and (optionally) KDF settings.</summary>
    public KeyEnvelope ChangePassword(string currentPassword, string newPassword, KeyEnvelope envelope, KdfParameters newParameters, DateTimeOffset now)
    {
        EnsurePasswordAcceptable(newPassword);
        using var dbKey = Unwrap(currentPassword, envelope);
        return Wrap(dbKey.Span, newPassword, newParameters, envelope.CreatedUtc, passwordChangedUtc: now);
    }

    private KeyEnvelope Wrap(ReadOnlySpan<byte> dbKey, string password, KdfParameters parameters, DateTimeOffset createdUtc, DateTimeOffset? passwordChangedUtc)
    {
        ValidateParameters(parameters);
        var salt = RandomNumberGenerator.GetBytes(kdf.SaltLength);
        var nonce = RandomNumberGenerator.GetBytes(NonceLength);
        var ciphertext = new byte[DatabaseKeyLength];
        var tag = new byte[TagLength];

        var envelope = new KeyEnvelope
        {
            FormatVersion = KeyEnvelope.CurrentFormatVersion,
            Kdf = parameters,
            SaltBase64 = Convert.ToBase64String(salt),
            WrapAlgorithm = KeyEnvelope.AesGcm256,
            NonceBase64 = Convert.ToBase64String(nonce),
            CiphertextBase64 = "",
            TagBase64 = "",
            CreatedUtc = createdUtc,
            PasswordChangedUtc = passwordChangedUtc,
        };

        using var kek = new SensitiveBytes(KekLength);
        kdf.DeriveKey(password, salt, parameters, kek.Span);
        using (var aes = new AesGcm(kek.Span, TagLength))
            aes.Encrypt(nonce, dbKey, ciphertext, tag, envelope.AssociatedData());

        return envelope with
        {
            CiphertextBase64 = Convert.ToBase64String(ciphertext),
            TagBase64 = Convert.ToBase64String(tag),
        };
    }

    private void ValidateParameters(KdfParameters p)
    {
        if (p.Algorithm != kdf.Algorithm)
            throw new NotSupportedException($"Unsupported key derivation '{p.Algorithm}'.");
        if (p.MemoryKiB < 8 || p.Iterations < 1 || p.Parallelism < 1)
            throw new InvalidDataException("The vault file contains invalid key-derivation settings.");
    }

    private static void EnsurePasswordAcceptable(string password)
    {
        var check = PasswordPolicy.Check(password);
        if (!check.IsAcceptable) throw new ArgumentException(check.Problem, nameof(password));
    }
}
