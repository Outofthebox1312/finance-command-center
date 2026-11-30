namespace FinanceCommandCenter.Core.Security;

/// <summary>Derives a key-encryption key from a password. Implemented in the Data project (libsodium Argon2id).</summary>
public interface IKeyDerivation
{
    /// <summary>The algorithm this implementation supports (for example <see cref="KdfParameters.Argon2id"/>).</summary>
    string Algorithm { get; }

    /// <summary>Required salt length in bytes.</summary>
    int SaltLength { get; }

    /// <summary>Derives <paramref name="output"/>.Length bytes. The caller must wipe the output after use.</summary>
    void DeriveKey(string password, ReadOnlySpan<byte> salt, KdfParameters parameters, Span<byte> output);
}
