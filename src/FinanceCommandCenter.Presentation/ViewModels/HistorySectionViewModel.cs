using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using FinanceCommandCenter.Core.Formatting;
using FinanceCommandCenter.Core.History;
using FinanceCommandCenter.Core.Import;

namespace FinanceCommandCenter.Presentation.ViewModels;

/// <summary>
/// Read-only view of the stored history for one sheet (Phase 3). Account management, editing and
/// filtering arrive in Phase 4.
/// </summary>
public sealed partial class HistorySectionViewModel : SectionViewModel
{
    public const int MaxListedRows = 300;
    private readonly IHistoryStore _history;

    public HistorySectionViewModel(string title, DatasetKind kind, IHistoryStore history) : base(title)
    {
        Kind = kind;
        _history = history;
        Refresh();
    }

    public DatasetKind Kind { get; }
    public bool IsBank => Kind == DatasetKind.Bank;
    public bool IsCosts => Kind == DatasetKind.Costs;
    public string Description => IsBank
        ? "Every bank transaction in your history, newest first. Filtering, account settings and editing come in Phase 4."
        : "Every purchase in your history, newest first. Category editing, tags and splits come in Phase 4.";

    public ObservableCollection<BankLine> BankRows { get; } = [];
    public ObservableCollection<CostLine> CostRows { get; } = [];

    [ObservableProperty] private string _countLine = "";
    [ObservableProperty] private bool _isEmpty;

    public void Refresh()
    {
        BankRows.Clear();
        CostRows.Clear();
        if (IsBank)
        {
            var rows = _history.LoadBank();
            foreach (var r in rows.OrderByDescending(r => r.TransactionDate).ThenByDescending(r => r.Id).Take(MaxListedRows))
                BankRows.Add(new BankLine((int)r.Id, DutchFormat.Date(r.TransactionDate), DutchFormat.Date(r.ValueDate),
                    DutchFormat.Money(r.InitialAmount, r.Currency), DutchFormat.Money(r.Cost, r.Currency), DutchFormat.Money(r.AmountLeft, r.Currency),
                    r.Description ?? "", $"Import #{r.BatchId}", r.Cost >= 0));
            IsEmpty = rows.Count == 0;
            CountLine = IsEmpty ? "No transactions yet. Import a workbook in the Import Centre."
                : $"{rows.Count} transaction(s) from {DutchFormat.Date(rows.Min(r => r.TransactionDate))} to {DutchFormat.Date(rows.Max(r => r.TransactionDate))}" +
                  (rows.Count > MaxListedRows ? $" (newest {MaxListedRows} shown)." : ".");
        }
        else
        {
            var rows = _history.LoadCosts();
            foreach (var c in rows.OrderByDescending(r => r.Date).ThenByDescending(r => r.Id).Take(MaxListedRows))
                CostRows.Add(new CostLine((int)c.Id, DutchFormat.Date(c.Date), c.Description, c.EffectiveCategory, c.EffectiveCategories2,
                    DutchFormat.Money(c.Cost, c.Currency), string.Join(", ", new[] { c.Name1, c.Name2 }.Where(n => n.Length > 0)),
                    c.HasOverride ? "Corrected" : $"Import #{c.BatchId}"));
            IsEmpty = rows.Count == 0;
            CountLine = IsEmpty ? "No purchases yet. Import a workbook in the Import Centre."
                : $"{rows.Count} purchase(s) from {DutchFormat.Date(rows.Min(r => r.Date))} to {DutchFormat.Date(rows.Max(r => r.Date))}" +
                  (rows.Count > MaxListedRows ? $" (newest {MaxListedRows} shown)." : ".");
        }
    }
}
