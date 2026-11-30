using FinanceCommandCenter.Core.Security;
using FinanceCommandCenter.Presentation.ViewModels;

namespace FinanceCommandCenter.Tests.Presentation;

public class ViewModelTests
{
    [Fact]
    public void First_run_shows_setup()
    {
        using var dir = new TempDirectory();
        using var main = new MainViewModel(TestSupport.NewVault(dir));
        Assert.IsType<SetupViewModel>(main.CurrentPage);
    }

    [Fact]
    public void Setup_requires_long_password_matching_repeat_and_typed_confirmation()
    {
        using var dir = new TempDirectory();
        var setup = new SetupViewModel(TestSupport.NewVault(dir), _ => { });
        Assert.Contains("NO recovery", setup.Warning);
        Assert.False(setup.CreateCommand.CanExecute(null));

        setup.Password = "short";
        setup.ConfirmPassword = "short";
        setup.ConfirmationText = PasswordPolicy.RequiredConfirmationPhrase;
        Assert.NotNull(setup.PasswordProblem);
        Assert.False(setup.CreateCommand.CanExecute(null));

        setup.Password = TestSupport.GoodPassword;
        setup.ConfirmPassword = TestSupport.GoodPassword + "x";
        Assert.NotNull(setup.MismatchMessage);
        Assert.False(setup.CreateCommand.CanExecute(null));

        setup.ConfirmPassword = TestSupport.GoodPassword;
        setup.ConfirmationText = "yes";
        Assert.False(setup.CreateCommand.CanExecute(null));

        setup.ConfirmationText = PasswordPolicy.RequiredConfirmationPhrase;
        Assert.Null(setup.PasswordProblem);
        Assert.Null(setup.MismatchMessage);
        Assert.True(setup.CreateCommand.CanExecute(null));
    }

    [Fact]
    public async Task Full_flow_setup_shell_lock_unlock()
    {
        using var dir = new TempDirectory();
        using var main = new MainViewModel(TestSupport.NewVault(dir));

        var setup = Assert.IsType<SetupViewModel>(main.CurrentPage);
        setup.Password = setup.ConfirmPassword = TestSupport.GoodPassword;
        setup.ConfirmationText = PasswordPolicy.RequiredConfirmationPhrase;
        await setup.CreateCommand.ExecuteAsync(null);

        var shell = Assert.IsType<ShellViewModel>(main.CurrentPage);
        Assert.True(main.IsUnlocked);
        Assert.Equal("", setup.Password); // password cleared from the ViewModel

        shell.LockCommand.Execute(null);
        Assert.False(main.IsUnlocked);
        var unlock = Assert.IsType<UnlockViewModel>(main.CurrentPage);

        unlock.Password = TestSupport.OtherPassword;
        var rejected = 0;
        unlock.PasswordRejected += (_, _) => rejected++;
        await unlock.UnlockCommand.ExecuteAsync(null);
        Assert.Equal("Incorrect password. Please try again.", unlock.ErrorMessage);
        Assert.Equal(1, unlock.FailedAttempts);
        Assert.Equal(1, rejected);
        Assert.Equal("", unlock.Password);
        Assert.Same(unlock, main.CurrentPage);

        unlock.Password = TestSupport.GoodPassword;
        await unlock.UnlockCommand.ExecuteAsync(null);
        Assert.IsType<ShellViewModel>(main.CurrentPage);
        Assert.True(main.IsUnlocked);
    }

    [Fact]
    public async Task Shell_has_the_eight_spec_sections_in_order()
    {
        using var dir = new TempDirectory();
        using var session = await TestSupport.NewVault(dir).CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken);
        var shell = new ShellViewModel(session, () => { });
        Assert.Equal(
            ["Financial Overview", "Account Overview", "Costs", "Reconciliation Centre",
             "Analytics and Reports", "Financial Goals", "Import Centre", "Settings and Security"],
            shell.Sections.Select(s => s.Title));
        Assert.Same(shell.Sections[0], shell.SelectedSection);
        var security = Assert.IsType<SecuritySectionViewModel>(shell.Sections[^1]);
        Assert.StartsWith("SQLite3 Multiple Ciphers", security.Info.EncryptionLibraryVersion);
    }

    [Fact]
    public async Task Missing_key_file_shows_a_problem_page_instead_of_setup()
    {
        using var dir = new TempDirectory();
        var vault = TestSupport.NewVault(dir);
        (await vault.CreateAsync(TestSupport.GoodPassword, TestContext.Current.CancellationToken)).Dispose();
        File.Delete(vault.VaultPath);

        using var main = new MainViewModel(vault);
        var problem = Assert.IsType<ProblemViewModel>(main.CurrentPage);
        Assert.Equal("Key file missing", problem.Title);
    }
}
