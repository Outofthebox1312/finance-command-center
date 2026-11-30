using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinanceCommandCenter.Core.Storage;

namespace FinanceCommandCenter.Presentation.ViewModels;

/// <summary>The unlocked main window: the eight navigation sections from SPEC §12.</summary>
public sealed partial class ShellViewModel : ObservableObject
{
    private readonly Action _lock;

    public ShellViewModel(IUnlockedSession session, Action lockAction)
    {
        _lock = lockAction;
        Sections =
        [
            new PlaceholderSectionViewModel("Financial Overview", "", "KPI cards, charts and alerts.", 6),
            new PlaceholderSectionViewModel("Account Overview", "", "Bank account balances and transactions.", 4),
            new PlaceholderSectionViewModel("Costs", "", "Detailed expenses, categories and people.", 4),
            new PlaceholderSectionViewModel("Reconciliation Centre", "", "Match bank movements to detailed costs.", 5),
            new PlaceholderSectionViewModel("Analytics and Reports", "", "Custom reports and comparisons.", 7),
            new PlaceholderSectionViewModel("Financial Goals", "", "Savings targets and progress.", 7),
            new PlaceholderSectionViewModel("Import Centre", "", "Drag and drop your monthly workbook.", 2),
            new SecuritySectionViewModel(session.GetInfo()),
        ];
        _selectedSection = Sections[0];
    }

    public ObservableCollection<SectionViewModel> Sections { get; }

    [ObservableProperty]
    private SectionViewModel _selectedSection;

    [RelayCommand]
    private void Lock() => _lock();
}

/// <summary>A navigation entry. <see cref="Glyph"/> is a Segoe MDL2/Fluent icon code point (built into Windows, no download).</summary>
public abstract class SectionViewModel(string title, string glyph) : ObservableObject
{
    public string Title { get; } = title;
    public string Glyph { get; } = glyph;
}

public sealed class PlaceholderSectionViewModel(string title, string glyph, string description, int phase)
    : SectionViewModel(title, glyph)
{
    public string Description { get; } = description;
    public int Phase { get; } = phase;
    public string ComingIn => $"This section is built in Phase {Phase}.";
}

public sealed class SecuritySectionViewModel(DatabaseInfo info) : SectionViewModel("Settings and Security", "")
{
    public DatabaseInfo Info { get; } = info;
    public string CreatedLocal => Info.CreatedUtc.ToLocalTime().ToString("dd-MM-yyyy HH:mm", System.Globalization.CultureInfo.GetCultureInfo("nl-NL"));
    public string OfflineStatement { get; } = "This app makes no network connections. Your data never leaves this PC.";
}
