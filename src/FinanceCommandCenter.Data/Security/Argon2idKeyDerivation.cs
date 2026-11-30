using FinanceCommandCenter.Core.Security;
using NSec.Cryptography;

namespace FinanceCommandCenter.Data.Security;

/// <summary>
/// Argon2id from libsodium (via NSec.Cryptography). libsodium is a widely used, audited library,
/// which satisfies D3 ("Argon2id if a maintained, vetted package exists").
/// </summary>
public sealed class Argon2idKeyDerivation : IKeyDerivation
{
    public string Algorithm => KdfParameters.Argon2id;

    public int SaltLength => 16; // libsodium crypto_pwhash_SALTBYTES

    public void DeriveKey(string password, ReadOnlySpan<byte> salt, KdfParameters parameters, Span<byte> output)
    {
        if (parameters.Algorithm != Algorithm)
            throw new NotSupportedException($"Unsupported key derivation '{parameters.Algorithm}'.");
        if (parameters.Parallelism != 1)
            throw new NotSupportedException("libsodium's Argon2id supports exactly one lane.");

        var algorithm = PasswordBasedKeyDerivationAlgorithm.Argon2id(new Argon2Parameters
        {
            DegreeOfParallelism = parameters.Parallelism,
            MemorySize = parameters.MemoryKiB,
            NumberOfPasses = parameters.Iterations,
        });
        algorithm.DeriveBytes(password, salt, output);
    }
}
