using FinanceCommandCenter.Core.Security;
using FinanceCommandCenter.Core.Storage;
using FinanceCommandCenter.Data;

namespace FinanceCommandCenter.Tests.Data;

public class LocalVaultTests
{
    [Fact]
    public async Task Create_then_unlock_with_the_same_password()
    {
        using var dir = new TempDirectory();
        var vault = TestSupport.NewVault(dir);
        Assert.Equal(VaultState.NotCreated, vault.GetState());

        using (var session = await vault.CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken))
        {
            var info = session.GetInfo();
            Assert.Equal(2, info.SchemaVersion);
            Assert.Contains("ChaCha20", info.Cipher);
        }
        Assert.Equal(VaultState.Ready, vault.GetState());

        using var reopened = await TestSupport.NewVault(dir).UnlockAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken);
        Assert.Equal(2, reopened.GetInfo().SchemaVersion);
    }

    [Fact]
    public async Task Wrong_password_does_not_unlock()
    {
        using var dir = new TempDirectory();
        var vault = TestSupport.NewVault(dir);
        (await vault.CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken)).Dispose();
        await Assert.ThrowsAsync<IncorrectPasswordException>(() => vault.UnlockAsync(TestSupport.OtherPassword, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Setup_never_overwrites_an_existing_store()
    {
        using var dir = new TempDirectory();
        var vault = TestSupport.NewVault(dir);
        (await vault.CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken)).Dispose();
        var before = await File.ReadAllBytesAsync(vault.DatabasePath, TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<InvalidOperationException>(() => vault.CreateAsync(TestSupport.OtherPassword, TestContext.Current.CancellationToken));
        Assert.Equal(before, await File.ReadAllBytesAsync(vault.DatabasePath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Missing_files_are_reported_not_recreated()
    {
        using var dir = new TempDirectory();
        var vault = TestSupport.NewVault(dir);
        (await vault.CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken)).Dispose();

        File.Move(vault.VaultPath, vault.VaultPath + ".moved");
        Assert.Equal(VaultState.KeyFileMissing, vault.GetState());
        await Assert.ThrowsAsync<InvalidOperationException>(() => vault.CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken));

        File.Move(vault.VaultPath + ".moved", vault.VaultPath);
        File.Move(vault.DatabasePath, vault.DatabasePath + ".moved");
        Assert.Equal(VaultState.DatabaseMissing, vault.GetState());
        await Assert.ThrowsAsync<InvalidOperationException>(() => vault.UnlockAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Key_file_from_another_vault_cannot_open_this_database()
    {
        using var dirA = new TempDirectory();
        using var dirB = new TempDirectory();
        var a = TestSupport.NewVault(dirA);
        var b = TestSupport.NewVault(dirB);
        (await a.CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken)).Dispose();
        (await b.CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken)).Dispose();

        File.Copy(b.VaultPath, a.VaultPath, overwrite: true);
        await Assert.ThrowsAsync<WrongDatabaseKeyException>(() => a.UnlockAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Change_password_keeps_the_data()
    {
        using var dir = new TempDirectory();
        var vault = TestSupport.NewVault(dir);
        DateTimeOffset created;
        using (var s = await vault.CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken)) created = s.GetInfo().CreatedUtc;

        await vault.ChangePasswordAsync(TestSupport.GoodPassword, TestSupport.OtherPassword, TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<IncorrectPasswordException>(() => vault.UnlockAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken));
        using var session = await vault.UnlockAsync(TestSupport.OtherPassword, TestContext.Current.CancellationToken);
        Assert.Equal(created, session.GetInfo().CreatedUtc);
    }

    [Fact]
    public async Task Vault_file_contains_no_password_or_raw_key()
    {
        using var dir = new TempDirectory();
        var vault = TestSupport.NewVault(dir);
        (await vault.CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken)).Dispose();
        var json = await File.ReadAllTextAsync(vault.VaultPath, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(TestSupport.GoodPassword, json);
        Assert.Contains("argon2id", json);
        Assert.Contains("aes-256-gcm", json);
        Assert.False(File.Exists(vault.VaultPath + ".tmp"));
    }

    [Fact]
    public async Task Locked_session_cannot_be_used()
    {
        using var dir = new TempDirectory();
        var session = await TestSupport.NewVault(dir).CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken);
        session.Dispose();
        Assert.Throws<ObjectDisposedException>(() => session.GetInfo());
    }
}
