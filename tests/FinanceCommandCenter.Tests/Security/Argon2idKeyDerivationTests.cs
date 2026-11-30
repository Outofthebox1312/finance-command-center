using System.Diagnostics;
using FinanceCommandCenter.Core.Security;
using FinanceCommandCenter.Data.Security;

namespace FinanceCommandCenter.Tests.Security;

public class Argon2idKeyDerivationTests
{
    private readonly Argon2idKeyDerivation _kdf = new();
    private readonly byte[] _salt = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();

    [Fact]
    public void Same_input_gives_same_key_and_different_salt_gives_different_key()
    {
        var a = new byte[32]; var b = new byte[32]; var c = new byte[32];
        _kdf.DeriveKey("password one two", _salt, TestSupport.FastKdf, a);
        _kdf.DeriveKey("password one two", _salt, TestSupport.FastKdf, b);
        var otherSalt = _salt.Reverse().ToArray();
        _kdf.DeriveKey("password one two", otherSalt, TestSupport.FastKdf, c);
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
    }

    [Fact]
    public void Memory_cost_changes_the_output()
    {
        var a = new byte[32]; var b = new byte[32];
        _kdf.DeriveKey("password one two", _salt, TestSupport.FastKdf, a);
        _kdf.DeriveKey("password one two", _salt, TestSupport.FastKdf with { MemoryKiB = 2048 }, b);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Production_settings_are_deliberately_slow_but_usable()
    {
        Assert.Equal(64 * 1024, KdfParameters.Default.MemoryKiB);
        var output = new byte[32];
        var sw = Stopwatch.StartNew();
        _kdf.DeriveKey("password one two", _salt, KdfParameters.Default, output);
        sw.Stop();
        // 64 MiB of work takes clearly longer than the 1 MiB test setting, and stays usable for unlocking.
        Assert.InRange(sw.Elapsed, TimeSpan.FromMilliseconds(20), TimeSpan.FromSeconds(10));
    }
}
