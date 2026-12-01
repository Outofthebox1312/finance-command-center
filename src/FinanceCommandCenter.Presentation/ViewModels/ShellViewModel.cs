using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinanceCommandCenter.Core.Storage;

namespace FinanceCommandCenter.Presentation.ViewModels;

/// <summary>The unlocked main window: the eight navigation sections from SPEC §12.</summary>
public sealed partial class ShellViewModel : ObservableObject
{
    private readonly Action _lock;

    public ShellViewModel(IUnlockedSession session, Action lockAction, ImportCentreViewModel? importCentre = null)
    {
        _lock = lockAction;
        importCentre ??= new ImportCentreViewModel(isDemo: false, picker: null, session.History);
        var bank = new AccountOverviewViewModel(session.History);
        var costs = new CostsSectionViewModel(session.History);
        var recon = new ReconciliationViewModel(session.History);
        importCentre.HistoryChanged += (_, _) => { bank.Refresh(); costs.Refresh(); recon.Refresh(); };
        bank.AccountsChanged += (_, _) => { importCentre.RefreshAccounts(); recon.Refresh(); };
        costs.HistoryChanged += (_, _) => recon.Refresh();
        Sections =
        [
            new PlaceholderSectionViewModel("Financial Overview", "KPI cards, charts and alerts.", 6),
            bank,
            costs,
            recon,
            new PlaceholderSectionViewModel("Analytics and Reports", "Custom reports and comparisons.", 7),
            new PlaceholderSectionViewModel("Financial Goals", "Savings targets and progress.", 7),
            importCentre,
            new SecuritySectionViewModel(session.GetInfo()),
        ];
        _selectedSection = Sections[0];
    }

    public ObservableCollection<SectionViewModel> Sections { get; }

    [ObservableProperty]
    private SectionViewModel _selectedSection;

    // Splits, tags and categories edited elsewhere change the spending summary: show fresh figures on every visit.
    partial void OnSelectedSectionChanged(SectionViewModel value)
    {
        if (value is ReconciliationViewModel recon) recon.Refresh();
    }

    [RelayCommand]
    private void Lock() => _lock();
}

/// <summary>A navigation entry.</summary>
public abstract class SectionViewModel(string title) : ObservableObject
{
    public string Title { get; } = title;
}

public sealed class PlaceholderSectionViewModel(string title, string description, int phase)
    : SectionViewModel(title)
{
    public string Description { get; } = description;
    public int Phase { get; } = phase;
    public string ComingIn => $"This section is built in Phase {Phase}.";
}

public sealed class SecuritySectionViewModel(DatabaseInfo info) : SectionViewModel("Settings and Security")
{
    public DatabaseInfo Info { get; } = info;
    // Fixed dd-MM-yyyy pattern (D14); invariant culture so it also works in the browser demo.
    public string CreatedLocal => Info.CreatedUtc.ToLocalTime().ToString("dd-MM-yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture);
    public string OfflineStatement { get; } = "This app makes no network connections. Your data never leaves this PC.";
}
