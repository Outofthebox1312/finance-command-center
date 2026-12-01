using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FinanceCommandCenter.Core.Security;
using FinanceCommandCenter.Data;
using FinanceCommandCenter.Presentation.Demo;
using FinanceCommandCenter.Presentation.ViewModels;

namespace FinanceCommandCenter.App.Tests;

/// <summary>
/// Drives the real screens with simulated typing and key presses. If the environment variable
/// PFCC_SCREENSHOT_DIR is set, a PNG of each screen is saved there (used for visual review).
/// </summary>
public class ScreenTests
{
    private static readonly KdfParameters FastKdf = new(KdfParameters.Argon2id, 1024, 1, 1);
    private const string Passphrase = "lamp river orange seven";

    [Fact]
    public Task Typing_through_setup_then_lock_and_unlock_works_on_the_real_screens() => Ui.Run(async () =>
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "pfcc-ui-tests", Guid.NewGuid().ToString("N"));
        try
        {
            using var main = new MainViewModel(new LocalVault(dataDir, FastKdf));
            var window = new MainWindow { DataContext = main, Width = 1200, Height = 780 };
            window.Show();
            Pump();
            Screenshot(window, "1-setup");

            // Type exactly like a user: password, Tab, repeat, Tab, confirmation, Enter.
            var setup = Assert.IsType<SetupViewModel>(main.CurrentPage);
            Find<TextBox>(window, "PasswordInput").Focus();
            window.KeyTextInput(Passphrase);
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            window.KeyTextInput(Passphrase);
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None); // "Show password" checkbox
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            window.KeyTextInput(PasswordPolicy.RequiredConfirmationPhrase);
            Pump();
            Assert.Equal(Passphrase, setup.Password);
            var passwordBox = Find<TextBox>(window, "PasswordInput");
            Assert.False(passwordBox.RevealPassword); // hidden by default
            Find<CheckBox>(window, "ShowPassword").IsChecked = true;
            Pump();
            Assert.True(passwordBox.RevealPassword);
            Assert.True(Find<TextBox>(window, "ConfirmInput").RevealPassword);
            Screenshot(window, "2b-setup-revealed");
            Find<CheckBox>(window, "ShowPassword").IsChecked = false;
            Pump();
            Assert.Equal(Passphrase, setup.ConfirmPassword);
            Assert.True(setup.CreateCommand.CanExecute(null));
            Screenshot(window, "2-setup-filled");

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            await WaitFor(() => main.CurrentPage is ShellViewModel);
            var shell = (ShellViewModel)main.CurrentPage!;
            Pump();
            Screenshot(window, "3-shell-overview");

            shell.SelectedSection = shell.Sections[^1];
            Pump();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.StartsWith("SQLite3 Multiple Ciphers") == true);
            Screenshot(window, "4-settings-security");

            // Ctrl+L locks.
            window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.Control);
            Pump();
            var unlock = Assert.IsType<UnlockViewModel>(main.CurrentPage);
            Assert.False(Find<TextBox>(window, "PasswordInput").RevealPassword); // reset after locking
            Screenshot(window, "5-unlock");

            Find<TextBox>(window, "PasswordInput").Focus();
            window.KeyTextInput("wrong password entirely");
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            await WaitFor(() => unlock.ErrorMessage is not null);
            Pump();
            Screenshot(window, "6-unlock-wrong");

            Find<TextBox>(window, "PasswordInput").Focus();
            window.KeyTextInput(Passphrase);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            await WaitFor(() => main.CurrentPage is ShellViewModel);
            Assert.True(main.IsUnlocked);
            window.Close();
        }
        finally
        {
            try { Directory.Delete(dataDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    });

    [Fact]
    public Task Every_section_renders() => Ui.Run(async () =>
    {
        var vault = new DemoVault();
        using var session = await vault.CreateAsync(Passphrase);
        var shell = new ShellViewModel(session, () => { });
        var window = new Window { Content = new Views.ShellView { DataContext = shell }, Width = 1200, Height = 780 };
        window.Show();
        foreach (var section in shell.Sections)
        {
            shell.SelectedSection = section;
            Pump();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == section.Title && t.Classes.Contains("heading"));
        }
        window.Close();
    });

    [Fact]
    public Task Import_centre_shows_previews_for_the_sample_workbooks() => Ui.Run(async () =>
    {
        var vault = new DemoVault();
        using var session = await vault.CreateAsync(Passphrase);
        var import = new ImportCentreViewModel(isDemo: true, picker: null, session.History);
        var shell = new ShellViewModel(session, () => { }, import);
        var window = new Window { Content = new Views.ShellView { DataContext = shell }, Width = 1280, Height = 900 };
        window.Show();
        shell.SelectedSection = import;
        Pump();
        Screenshot(window, "7-import-empty");

        foreach (var key in new[] { "clean", "problems", "needs-mapping" })
        {
            await import.LoadSampleCommand.ExecuteAsync(key);
            Pump();
            Assert.True(import.HasPreview);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == import.Verdict && t.IsEffectivelyVisible);
            Screenshot(window, "8-import-" + key);
        }
        window.Close();
    });

    [Fact]
    public Task Monthly_import_review_approve_and_rollback_on_the_real_screens() => Ui.Run(async () =>
    {
        var vault = new DemoVault();
        using var session = await vault.CreateAsync(Passphrase);
        var import = new ImportCentreViewModel(isDemo: true, picker: null, session.History);
        var shell = new ShellViewModel(session, () => { }, import);
        var window = new Window { Content = new Views.ShellView { DataContext = shell }, Width = 1280, Height = 900 };
        window.Show();
        shell.SelectedSection = import;
        Pump();

        await import.LoadSampleCommand.ExecuteAsync("clean");
        Pump();
        var approve = Find<Button>(window, "ApproveButton");
        Assert.True(approve.IsEffectivelyVisible);
        Assert.StartsWith("Approve import: add 86", approve.Content as string);
        Screenshot(window, "9-import-first-preview");
        approve.Command!.Execute(null); // same as a click
        Pump();
        Assert.True(Find<Border>(window, "SuccessBox").IsEffectivelyVisible);
        Assert.True(Find<ItemsControl>(window, "BatchList").IsEffectivelyVisible);
        Screenshot(window, "10-import-saved");

        await import.LoadSampleCommand.ExecuteAsync("next-month");
        Pump();
        var combos = window.GetVisualDescendants().OfType<ComboBox>().Where(c => c.Name == "DecisionCombo").ToList();
        Assert.Equal(2, combos.Count);
        Assert.All(combos, c => Assert.NotNull(c.SelectedItem));
        // The user changes a decision with the drop-down: the approve button updates.
        var description = combos.Single(c => c.DataContext is ReviewItemViewModel { Kind: Core.History.MatchKind.PossibleChange });
        description.SelectedIndex = description.Items.Cast<DecisionOption>().ToList().FindIndex(o => o.Value == Core.History.RowDecision.UpdateExisting);
        Pump();
        Assert.Equal("Approve import: add 16, update 2", Find<Button>(window, "ApproveButton").Content);
        Find<ScrollViewer>(window, "Scroller").Offset = new Avalonia.Vector(0, 520);
        Screenshot(window, "11-import-next-month-review");
        Find<Button>(window, "ApproveButton").Command!.Execute(null);
        Pump();

        shell.SelectedSection = shell.Sections.Single(s => s.Title == "Account Overview");
        Pump();
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "CountLine" && t.Text!.StartsWith("53 transaction(s)"));
        Screenshot(window, "12-account-overview-history");
        shell.SelectedSection = shell.Sections.Single(s => s.Title == "Costs");
        Pump();
        Screenshot(window, "13-costs-history");

        shell.SelectedSection = import;
        Pump();
        import.AskRollbackCommand.Execute(import.Batches[0]);
        Pump();
        Assert.True(Find<Button>(window, "ConfirmRollbackButton").IsEffectivelyVisible);
        Screenshot(window, "14-rollback-confirm");
        window.Close();
    });

    [Fact]
    public Task Accounts_can_be_added_and_imported_into_on_the_real_screens() => Ui.Run(async () =>
    {
        var vault = new DemoVault();
        using var session = await vault.CreateAsync(Passphrase);
        var import = new ImportCentreViewModel(isDemo: true, picker: null, session.History);
        var shell = new ShellViewModel(session, () => { }, import);
        var window = new Window { Content = new Views.ShellView { DataContext = shell }, Width = 1280, Height = 900 };
        window.Show();
        await import.LoadSampleCommand.ExecuteAsync("clean");
        import.ApproveCommand.Execute(null);

        var accounts = Assert.IsType<AccountOverviewViewModel>(shell.Sections.Single(s => s.Title == "Account Overview"));
        shell.SelectedSection = accounts;
        Pump();
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "BalanceText" && t.Text!.StartsWith("€ "));
        Screenshot(window, "15-account-overview");

        // Add an account by typing into the editor.
        Find<Button>(window, "AddAccountButton").Command!.Execute(null);
        Pump();
        Assert.True(Find<Border>(window, "AccountEditor").IsEffectivelyVisible);
        Find<TextBox>(window, "AccountNameInput").Focus();
        window.KeyTextInput("Savings");
        Find<TextBox>(window, "AccountGroupInput").Focus();
        window.KeyTextInput("Family");
        Find<ComboBox>(window, "AccountTypeCombo").SelectedIndex = 1; // Savings account
        Pump();
        Screenshot(window, "16-account-editor");
        Find<Button>(window, "SaveAccountButton").Command!.Execute(null);
        Pump();
        Assert.Equal(2, accounts.Accounts.Count);
        Assert.Equal(Core.Accounts.AccountType.Savings, session.History.ListAccounts().Single(a => a.Name == "Savings").Type);

        // Choose the new account in the Import Centre and import its bank sheet.
        shell.SelectedSection = import;
        Pump();
        var combo = Find<ComboBox>(window, "ImportAccountCombo");
        combo.SelectedItem = import.Accounts.Single(a => a.Name == "Savings");
        // Changing the account checks the open workbook again for that account; wait until that is done.
        await WaitFor(() => !import.IsBusy);
        Assert.Contains("bank sheet goes to: Savings", import.FileLine);
        await import.LoadSampleCommand.ExecuteAsync("savings");
        Assert.Equal("sample-savings.xlsx", import.Preview!.FileName);
        Pump();
        Screenshot(window, "17-import-into-savings");
        import.ApproveCommand.Execute(null);

        shell.SelectedSection = accounts;
        Pump();
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "BalanceText" && t.Text == "€ 7.065,30");
        Screenshot(window, "18-two-accounts");
        window.Close();
    });

    [Fact]
    public Task Costs_bulk_edit_tags_and_split_on_the_real_screens() => Ui.Run(async () =>
    {
        var vault = new DemoVault();
        using var session = await vault.CreateAsync(Passphrase);
        var import = new ImportCentreViewModel(isDemo: true, picker: null, session.History);
        var shell = new ShellViewModel(session, () => { }, import);
        var window = new Window { Content = new Views.ShellView { DataContext = shell }, Width = 1400, Height = 900 };
        window.Show();
        await import.LoadSampleCommand.ExecuteAsync("clean");
        import.ApproveCommand.Execute(null);

        var costs = Assert.IsType<CostsSectionViewModel>(shell.Sections.Single(s => s.Title == "Costs"));
        shell.SelectedSection = costs;
        Pump();
        Screenshot(window, "19-costs");

        // Tick two rows: the bulk bar appears.
        var checks = window.GetVisualDescendants().OfType<CheckBox>().Where(c => c.Name == "RowCheck").Take(2).ToList();
        foreach (var c in checks) c.IsChecked = true;
        Pump();
        Assert.True(Find<Border>(window, "BulkBar").IsEffectivelyVisible);
        Find<AutoCompleteBox>(window, "BulkCategoryInput").Text = "Party supplies";
        Find<AutoCompleteBox>(window, "BulkTagInput").Text = "Birthday";
        Pump();
        Screenshot(window, "20-costs-bulk");
        Find<Button>(window, "BulkCategoryButton").Command!.Execute(null);
        Find<Button>(window, "BulkAddTagButton").Command!.Execute(null);
        Pump();
        Assert.Equal(2, session.History.LoadCosts().Count(c => c.EffectiveCategory == "Party supplies"));
        Assert.Equal(2, session.History.LoadTags().Count);

        // Open a purchase and split it.
        var row = costs.Rows.First(r => r.Record.Cost > 10m);
        costs.OpenPurchaseCommand.Execute(row);
        Pump();
        Assert.True(Find<Border>(window, "PurchaseEditor").IsEffectivelyVisible);
        Find<Button>(window, "StartSplitButton").Command!.Execute(null);
        costs.SplitParts[0].Amount = "5,00";
        costs.SplitParts[1].Amount = Core.Formatting.DutchFormat.Money(row.Record.Cost - 5m).Replace("€ ", "");
        costs.SplitParts[1].Category = "Household";
        Pump();
        Assert.True(Find<TextBlock>(window, "SplitRemainder").IsEffectivelyVisible);
        Screenshot(window, "21-costs-split");
        Find<Button>(window, "SaveSplitButton").Command!.Execute(null);
        Pump();
        Assert.Equal(2, session.History.LoadSplits()[row.Id].Count);
        window.Close();
    });

    [Fact]
    public Task Reconciliation_centre_confirms_matches_on_the_real_screens() => Ui.Run(async () =>
    {
        var vault = new DemoVault();
        using var session = await vault.CreateAsync(Passphrase);
        var import = new ImportCentreViewModel(isDemo: true, picker: null, session.History);
        var shell = new ShellViewModel(session, () => { }, import);
        var window = new Window { Content = new Views.ShellView { DataContext = shell }, Width = 1400, Height = 900 };
        window.Show();
        await import.LoadSampleCommand.ExecuteAsync("clean");
        import.ApproveCommand.Execute(null);

        var recon = Assert.IsType<ReconciliationViewModel>(shell.Sections.Single(s => s.Title == "Reconciliation Centre"));
        shell.SelectedSection = recon;
        Pump();
        Assert.True(Find<ItemsControl>(window, "SuggestionList").IsEffectivelyVisible);
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "StatusLine" && t.Text!.Contains("still to review"));
        Screenshot(window, "22-recon-suggestions");

        // Confirm one suggestion with its button.
        var before = recon.Suggestions.Count;
        window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ConfirmSuggestionButton").Command!
            .Execute(recon.Suggestions[0]);
        Pump();
        Assert.Equal(before - 1, recon.Suggestions.Count);
        Assert.True(Find<Border>(window, "MessageBox").IsEffectivelyVisible);

        // Reconcile the cash withdrawal by hand on the "To review" tab.
        var tabs = Find<TabControl>(window, "Tabs");
        tabs.SelectedIndex = 1;
        Pump();
        recon.SelectedBank = recon.BankToReview.Single(b => b.Description.StartsWith("Cash withdrawal"));
        Pump();
        Assert.True(Find<Border>(window, "BankPanel").IsEffectivelyVisible);
        Assert.True(Find<Button>(window, "CashSpentButton").IsEffectivelyVisible);
        Screenshot(window, "23-recon-to-review");
        Find<Button>(window, "CashSpentButton").Command!.Execute(null);
        Pump();
        Assert.Equal(2, session.History.ListReconMatches().Count);

        tabs.SelectedIndex = 2;
        Pump();
        Assert.True(Find<Border>(window, "ProvisionalBanner").IsEffectivelyVisible);
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "3. Confirmed spending (EUR)" && t.IsEffectivelyVisible);
        Screenshot(window, "24-recon-summary");

        tabs.SelectedIndex = 3;
        Pump();
        Assert.Equal(2, recon.History.Count);
        Screenshot(window, "25-recon-history");
        tabs.SelectedIndex = 4;
        Pump();
        Assert.True(Find<TextBlock>(window, "ChecksLine").IsEffectivelyVisible);
        Screenshot(window, "26-recon-checks");
        window.Close();
    });

    [Fact]
    public Task Demo_mode_shows_the_made_up_data_banner() => Ui.Run(() =>
    {
        using var main = new MainViewModel(new DemoVault(), isDemo: true);
        var window = new MainWindow { DataContext = main, Width = 1200, Height = 780 };
        window.Show();
        Pump();
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.StartsWith("DEMO VERSION") == true && t.IsEffectivelyVisible);
        Screenshot(window, "0-demo-banner");
        window.Close();
    });

    [Fact]
    public Task Real_app_does_not_show_the_demo_banner() => Ui.Run(() =>
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "pfcc-ui-tests", Guid.NewGuid().ToString("N"));
        using var main = new MainViewModel(new LocalVault(dataDir, FastKdf));
        var window = new MainWindow { DataContext = main };
        window.Show();
        Pump();
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.StartsWith("DEMO VERSION") == true && t.IsEffectivelyVisible);
        window.Close();
    });

    private static T Find<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(25);
            Pump();
        }
        Assert.True(condition(), "Timed out waiting for the screen to change.");
    }

    private static void Screenshot(Window window, string name)
    {
        var dir = Environment.GetEnvironmentVariable("PFCC_SCREENSHOT_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        Pump();
        using var frame = window.CaptureRenderedFrame();
        using var file = File.Create(Path.Combine(dir, name + ".png"));
#pragma warning disable CS0618 // default PNG encoding is fine for review screenshots
        frame?.Save(file);
#pragma warning restore CS0618
    }
}
