namespace FinanceCommandCenter.Core.Security;

/// <summary>
/// Settings for turning a password into a key-encryption key. They are stored (not secret) next to
/// the wrapped key so they can be strengthened later without breaking existing vaults.
/// </summary>
/// <param name="Algorithm">Currently always <see cref="Argon2id"/>.</param>
/// <param name="MemoryKiB">Memory cost in KiB.</param>
/// <param name="Iterations">Number of passes over memory.</param>
/// <param name="Parallelism">Lanes (libsodium supports only 1).</param>
public sealed record KdfParameters(string Algorithm, int MemoryKiB, int Iterations, int Parallelism)
{
    public const string Argon2id = "argon2id";

    /// <summary>
    /// Production default: 64 MiB, 3 passes, 1 lane. Stronger than the OWASP minimum
    /// (19 MiB, 2 passes) while unlocking in well under a second on a normal PC.
    /// </summary>
    public static KdfParameters Default { get; } = new(Argon2id, 64 * 1024, 3, 1);
}
