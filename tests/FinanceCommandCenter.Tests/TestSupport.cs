using FinanceCommandCenter.Core.Security;
using FinanceCommandCenter.Data;

namespace FinanceCommandCenter.Tests;

/// <summary>Shared helpers. Uses only synthetic data and throw-away temp folders.</summary>
public static class TestSupport
{
    /// <summary>Very light Argon2id settings so tests run fast. Production uses <see cref="KdfParameters.Default"/>.</summary>
    public static readonly KdfParameters FastKdf = new(KdfParameters.Argon2id, 1024, 1, 1);

    public const string GoodPassword = "correct horse battery staple";
    public const string OtherPassword = "another long passphrase here";

    public static LocalVault NewVault(TempDirectory dir) => new(dir.Path, FastKdf);
}

public sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pfcc-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
