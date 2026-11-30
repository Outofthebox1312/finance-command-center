using FinanceCommandCenter.Core.Security;
using FinanceCommandCenter.Data.Security;

namespace FinanceCommandCenter.Tests.Security;

public class KeyWrapperTests
{
    private readonly KeyWrapper _wrapper = new(new Argon2idKeyDerivation());
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Correct_password_returns_the_same_database_key()
    {
        var (envelope, key) = _wrapper.CreateNew(TestSupport.GoodPassword, TestSupport.FastKdf, Now);
        using (key)
        using (var unwrapped = _wrapper.Unwrap(TestSupport.GoodPassword, envelope))
        {
            Assert.Equal(32, unwrapped.Length);
            Assert.True(key.Span.SequenceEqual(unwrapped.Span));
        }
    }

    [Fact]
    public void Wrong_password_is_rejected()
    {
        var (envelope, key) = _wrapper.CreateNew(TestSupport.GoodPassword, TestSupport.FastKdf, Now);
        key.Dispose();
        Assert.Throws<IncorrectPasswordException>(() => _wrapper.Unwrap(TestSupport.OtherPassword, envelope));
        Assert.Throws<IncorrectPasswordException>(() => _wrapper.Unwrap(TestSupport.GoodPassword.ToUpperInvariant(), envelope));
    }

    [Fact]
    public void Database_key_is_random_and_never_derived_from_the_password()
    {
        var (e1, k1) = _wrapper.CreateNew(TestSupport.GoodPassword, TestSupport.FastKdf, Now);
        var (e2, k2) = _wrapper.CreateNew(TestSupport.GoodPassword, TestSupport.FastKdf, Now);
        using (k1) using (k2)
        {
            Assert.False(k1.Span.SequenceEqual(k2.Span));
            Assert.NotEqual(e1.SaltBase64, e2.SaltBase64);
            Assert.NotEqual(e1.NonceBase64, e2.NonceBase64);
        }
    }

    [Fact]
    public void Tampering_with_stored_settings_is_detected()
    {
        var (envelope, key) = _wrapper.CreateNew(TestSupport.GoodPassword, TestSupport.FastKdf, Now);
        key.Dispose();
        // An attacker weakening the KDF settings in the file must not get a valid unwrap.
        var weakened = envelope with { Kdf = envelope.Kdf with { MemoryKiB = 512 } };
        Assert.Throws<IncorrectPasswordException>(() => _wrapper.Unwrap(TestSupport.GoodPassword, weakened));

        var ct = Convert.FromBase64String(envelope.CiphertextBase64);
        ct[0] ^= 0x01;
        var flipped = envelope with { CiphertextBase64 = Convert.ToBase64String(ct) };
        Assert.Throws<IncorrectPasswordException>(() => _wrapper.Unwrap(TestSupport.GoodPassword, flipped));
    }

    [Fact]
    public void Short_password_cannot_create_a_vault()
    {
        Assert.Throws<ArgumentException>(() => _wrapper.CreateNew("too short", TestSupport.FastKdf, Now));
    }

    [Fact]
    public void Change_password_keeps_the_database_key()
    {
        var (envelope, key) = _wrapper.CreateNew(TestSupport.GoodPassword, TestSupport.FastKdf, Now);
        using (key)
        {
            var changed = _wrapper.ChangePassword(TestSupport.GoodPassword, TestSupport.OtherPassword, envelope, TestSupport.FastKdf, Now.AddDays(1));
            Assert.Throws<IncorrectPasswordException>(() => _wrapper.Unwrap(TestSupport.GoodPassword, changed));
            using var unwrapped = _wrapper.Unwrap(TestSupport.OtherPassword, changed);
            Assert.True(key.Span.SequenceEqual(unwrapped.Span));
            Assert.Equal(Now.AddDays(1), changed.PasswordChangedUtc);
        }
    }

    [Fact]
    public void Change_password_requires_the_current_password()
    {
        var (envelope, key) = _wrapper.CreateNew(TestSupport.GoodPassword, TestSupport.FastKdf, Now);
        key.Dispose();
        Assert.Throws<IncorrectPasswordException>(() =>
            _wrapper.ChangePassword(TestSupport.OtherPassword, "a brand new passphrase", envelope, TestSupport.FastKdf, Now));
    }

    [Fact]
    public void Sensitive_bytes_are_wiped_on_dispose()
    {
        var raw = new byte[] { 1, 2, 3, 4 };
        new SensitiveBytes(raw).Dispose();
        Assert.All(raw, b => Assert.Equal(0, b));
    }
}
