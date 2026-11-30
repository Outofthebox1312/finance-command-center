using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinanceCommandCenter.Core.Storage;

namespace FinanceCommandCenter.Presentation.ViewModels;

/// <summary>
/// Root of the app. Decides which screen is shown: first-time setup, unlock, the main shell, or a
/// problem screen when the data folder is incomplete.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IVault _vault;
    private IUnlockedSession? _session;

    [ObservableProperty]
    private ObservableObject? _currentPage;

    private readonly IWorkbookPicker? _picker;

    public MainViewModel(IVault vault, bool isDemo = false, IWorkbookPicker? picker = null)
    {
        _vault = vault;
        IsDemo = isDemo;
        _picker = picker;
        ShowStartPage();
    }

    /// <summary>True in the online browser demo (D35): made-up data only, nothing saved or encrypted.</summary>
    public bool IsDemo { get; }

    public string DemoNotice { get; } =
        "DEMO VERSION: runs in your browser with made-up data only. Nothing is saved or encrypted. Never enter real financial data here.";

    public bool IsUnlocked => _session is not null;

    internal void ShowStartPage()
    {
        CurrentPage = _vault.GetState() switch
        {
            VaultState.NotCreated => new SetupViewModel(_vault, OnUnlocked),
            VaultState.Ready => new UnlockViewModel(_vault, OnUnlocked),
            VaultState.KeyFileMissing => new ProblemViewModel(
                "Key file missing",
                $"The encrypted database exists, but its key file (vault.key.json) is missing from:\n{_vault.DataDirectory}\n\n" +
                "Without that file the data cannot be opened. If you have a backup of the folder, close the app and restore the file. " +
                "The app will not create a new database over your existing one."),
            VaultState.DatabaseMissing => new ProblemViewModel(
                "Database missing",
                $"The key file exists, but the database file (finance.db) is missing from:\n{_vault.DataDirectory}\n\n" +
                "If you moved or backed it up, close the app and put it back. The app will not create a new database automatically."),
            _ => throw new InvalidOperationException(),
        };
    }

    private void OnUnlocked(IUnlockedSession session)
    {
        _session = session;
        OnPropertyChanged(nameof(IsUnlocked));
        CurrentPage = new ShellViewModel(session, Lock, new ImportCentreViewModel(IsDemo, _picker, session.History));
    }

    /// <summary>Closes the database, wipes the key from memory and returns to the unlock screen.</summary>
    public void Lock()
    {
        _session?.Dispose();
        _session = null;
        OnPropertyChanged(nameof(IsUnlocked));
        ShowStartPage();
    }

    /// <summary>Window-wide Ctrl+L. Does nothing unless the app is unlocked.</summary>
    [RelayCommand]
    private void LockShortcut()
    {
        if (IsUnlocked) Lock();
    }

    public void Dispose()
    {
        _session?.Dispose();
        _session = null;
    }
}
