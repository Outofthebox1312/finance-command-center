namespace FinanceCommandCenter.Core.Security;

/// <summary>
/// The stored, password-wrapped database key ("vault.key.json"). Contains no secret in readable form:
/// the database key is encrypted with AES-256-GCM under a key derived from the password.
/// Losing this file (or the password) makes the database permanently unreadable.
/// </summary>
public sealed record KeyEnvelope
{
    public const int CurrentFormatVersion = 1;
    public const string AesGcm256 = "aes-256-gcm";

    public required int FormatVersion { get; init; }
    public required KdfParameters Kdf { get; init; }
    public required string SaltBase64 { get; init; }
    public required string WrapAlgorithm { get; init; }
    public required string NonceBase64 { get; init; }
    public required string CiphertextBase64 { get; init; }
    public required string TagBase64 { get; init; }
    public required DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset? PasswordChangedUtc { get; init; }

    /// <summary>
    /// Header bytes authenticated (not encrypted) by AES-GCM, so tampering with the stored
    /// settings (for example weakening the KDF) makes unwrapping fail.
    /// </summary>
    internal byte[] AssociatedData() => System.Text.Encoding.UTF8.GetBytes(
        $"pfcc-vault|v{FormatVersion}|{Kdf.Algorithm}|m={Kdf.MemoryKiB}|t={Kdf.Iterations}|p={Kdf.Parallelism}|salt={SaltBase64}|wrap={WrapAlgorithm}");
}
