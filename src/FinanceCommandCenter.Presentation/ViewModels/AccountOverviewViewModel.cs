using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinanceCommandCenter.Core.Accounts;
using FinanceCommandCenter.Core.Formatting;
using FinanceCommandCenter.Core.History;

namespace FinanceCommandCenter.Presentation.ViewModels;

/// <summary>
/// Account Overview (Phase 4, SPEC §15): account cards with the latest reliable balance, group totals per currency,
/// balance discrepancy warnings, account settings and the transaction history with filters.
/// </summary>
public sealed partial class AccountOverviewViewModel : SectionViewModel
{
    public const int MaxListedRows = 300;
    public const int MaxListedDiscrepancies = 50;
    private readonly IHistoryStore _history;
    private readonly TimeProvider _time;
    private IReadOnlyList<AccountProfile> _accounts = [];

    public AccountOverviewViewModel(IHistoryStore history, TimeProvider? time = null) : base("Account Overview")
    {
        _history = history;
        _time = time ?? TimeProvider.System;
        Refresh();
    }

    /// <summary>Raised after an account was added, changed or removed (the Import Centre lists the accounts).</summary>
    public event EventHandler? AccountsChanged;

    public string Description =>
        "Your accounts and their latest balance, worked out from the balances in your bank sheet. " +
        "Amounts left from different days are never added up; group totals add each account's latest balance, per currency.";

    public ObservableCollection<AccountCardViewModel> Accounts { get; } = [];
    public ObservableCollection<GroupTotalLine> GroupTotals { get; } = [];
    public ObservableCollection<DiscrepancyLine> Discrepancies { get; } = [];
    public ObservableCollection<AccountTransactionLine> Rows { get; } = [];
    public ObservableCollection<AccountFilterOption> FilterOptions { get; } = [];
    public IReadOnlyList<AccountTypeOption> TypeOptions { get; } =
        Enum.GetValues<AccountType>().Select(t => new AccountTypeOption(t, AccountRules.TypeName(t))).ToList();

    [ObservableProperty] private bool _hasGroupTotals;
    [ObservableProperty] private bool _hasDiscrepancies;
    [ObservableProperty] private string _discrepancyLine = "";
    [ObservableProperty] private string _countLine = "";
    [ObservableProperty] private bool _hasRows;
    [ObservableProperty] private string? _message;
    [ObservableProperty] private string? _errorMessage;

    [ObservableProperty] private AccountFilterOption? _selectedFilter;
    [ObservableProperty] private string _searchText = "";
    partial void OnSelectedFilterChanged(AccountFilterOption? value) => FillRows();
    partial void OnSearchTextChanged(string value) => FillRows();

    // ---- account editor ----
    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private string _editTitle = "";
    [ObservableProperty] private string _editName = "";
    [ObservableProperty] private string _editCurrency = "EUR";
    [ObservableProperty] private AccountTypeOption? _editType;
    [ObservableProperty] private string _editGroup = "";
    [ObservableProperty] private bool _canEditCurrency = true;
    [ObservableProperty] private string _currencyNote = "";
    [ObservableProperty] private string? _editError;
    private long? _editingId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingRemoval), nameof(PendingRemovalText))]
    private AccountCardViewModel? _pendingRemoval;
    public bool HasPendingRemoval => PendingRemoval is not null;
    public string PendingRemovalText => PendingRemoval is { } a ? $"Remove the account '{a.Name}'? It has no transactions, so nothing else changes." : "";

    public void Refresh()
    {
        _accounts = _history.ListAccounts();
        var rows = _history.LoadBank();
        var reports = _accounts.Select(a => AccountBalances.Calculate(a, rows)).ToList();

        Accounts.Clear();
        foreach (var r in reports) Accounts.Add(AccountCardViewModel.From(r));

        GroupTotals.Clear();
        var totals = AccountBalances.GroupTotals(reports);
        // Only worth showing when a group actually combines accounts or there are several groups.
        if (_accounts.Count > 1)
            foreach (var t in totals)
                GroupTotals.Add(new GroupTotalLine(t.Group, $"{t.Accounts} account(s) · {t.Currency}", DutchFormat.Money(t.Total, t.Currency),
                    t.AllReliable ? "" : "Includes a balance that is not certain."));
        HasGroupTotals = GroupTotals.Count > 0;

        Discrepancies.Clear();
        var all = reports.SelectMany(r =>
                r.Breaks.Select(b => (Date: b.Date, Line: new DiscrepancyLine(r.Account.Name, DutchFormat.Date(b.Date),
                    $"Balance before was {DutchFormat.Money(b.BalanceBefore, r.Account.Currency)}, but on {DutchFormat.Date(b.PreviousDate)} the balance ended at " +
                    $"{DutchFormat.Money(b.PreviousBalanceAfter, r.Account.Currency)} (difference {DutchFormat.Money(b.Difference, r.Account.Currency)}). " +
                    "Transactions may be missing in between.")))
                .Concat(r.ArithmeticFailures.Select(f => (Date: f.TransactionDate, Line: new DiscrepancyLine(r.Account.Name, DutchFormat.Date(f.TransactionDate),
                    $"Does not add up: {DutchFormat.Money(f.InitialAmount, f.Currency)} + {DutchFormat.Money(f.Cost, f.Currency)} ≠ {DutchFormat.Money(f.AmountLeft, f.Currency)} " +
                    $"(difference {DutchFormat.Money(f.InitialAmount + f.Cost - f.AmountLeft, f.Currency)}).")))))
            .OrderByDescending(x => x.Date).ToList();
        foreach (var d in all.Take(MaxListedDiscrepancies)) Discrepancies.Add(d.Line);
        HasDiscrepancies = Discrepancies.Count > 0;
        DiscrepancyLine = all.Count switch
        {
            0 => "No balance discrepancies: every balance follows on from the previous one.",
            var n when n > MaxListedDiscrepancies => $"{n} balance warnings (newest {MaxListedDiscrepancies} shown).",
            var n => $"{n} balance warning(s), newest first. Your data is not changed; these are for checking.",
        };

        var keep = SelectedFilter?.Key;
        FilterOptions.Clear();
        FilterOptions.Add(new AccountFilterOption(null, "All accounts"));
        foreach (var a in _accounts) FilterOptions.Add(new AccountFilterOption(a.Key, a.Name));
#pragma warning disable MVVMTK0034 // set the field on purpose: a refreshed list must not trigger the change handler
        _selectedFilter = FilterOptions.FirstOrDefault(f => f.Key == keep) ?? FilterOptions[0];
#pragma warning restore MVVMTK0034
        OnPropertyChanged(nameof(SelectedFilter));
        FillRows();
    }

    private void FillRows()
    {
        Rows.Clear();
        var names = _accounts.ToDictionary(a => a.Key, a => a.Name);
        var search = SearchText.Trim();
        var rows = _history.LoadBank()
            .Where(r => SelectedFilter?.Key is not { } k || r.AccountProfile == k)
            .Where(r => search.Length == 0 || Matches(r, search))
            .ToList();
        foreach (var r in rows.OrderByDescending(r => r.TransactionDate).ThenByDescending(r => r.Id).Take(MaxListedRows))
            Rows.Add(new AccountTransactionLine(names.GetValueOrDefault(r.AccountProfile, r.AccountProfile), DutchFormat.Date(r.TransactionDate),
                DutchFormat.Date(r.ValueDate), DutchFormat.Money(r.InitialAmount, r.Currency), DutchFormat.Money(r.Cost, r.Currency),
                DutchFormat.Money(r.AmountLeft, r.Currency), r.Description ?? "", $"Import #{r.BatchId}"));
        HasRows = rows.Count > 0;
        var total = _history.LoadBank().Count;
        CountLine = total == 0 ? "No transactions yet. Import a workbook in the Import Centre."
            : rows.Count == 0 ? "No transactions match the filter."
            : $"{rows.Count} transaction(s) from {DutchFormat.Date(rows.Min(r => r.TransactionDate))} to {DutchFormat.Date(rows.Max(r => r.TransactionDate))}" +
              (rows.Count > MaxListedRows ? $" (newest {MaxListedRows} shown)." : ".");
    }

    /// <summary>Description contains the text (any capitals), or an amount shown as € 1.234,56 / 1234,56 / 1234.56 contains it.</summary>
    private static bool Matches(StoredBankRow r, string search) =>
        (r.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
        AmountTexts(r.Cost).Any(t => t.Contains(search, StringComparison.Ordinal));

    internal static IEnumerable<string> AmountTexts(decimal amount)
    {
        var dutch = DutchFormat.Money(amount).Replace("€ ", "");
        yield return dutch;
        yield return dutch.Replace(".", "");
        yield return amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    // ---- commands ----
    [RelayCommand]
    private void NewAccount()
    {
        _editingId = null;
        EditTitle = "New account";
        EditName = "";
        EditCurrency = "EUR";
        EditType = TypeOptions[0];
        EditGroup = "";
        CanEditCurrency = true;
        CurrencyNote = "The bank sheet has no currency column, so all transactions imported into this account use this currency.";
        EditError = null;
        IsEditing = true;
    }

    [RelayCommand]
    private void Edit(AccountCardViewModel card)
    {
        var a = _accounts.First(x => x.Id == card.Id);
        _editingId = a.Id;
        EditTitle = $"Edit '{a.Name}'";
        EditName = a.Name;
        EditCurrency = a.Currency;
        EditType = TypeOptions.First(t => t.Value == a.Type);
        EditGroup = a.Group;
        CanEditCurrency = card.Transactions == 0;
        CurrencyNote = CanEditCurrency
            ? "The bank sheet has no currency column, so all transactions imported into this account use this currency."
            : "The currency cannot be changed because this account already has transactions.";
        EditError = null;
        IsEditing = true;
    }

    [RelayCommand]
    private void CancelEdit()
    {
        IsEditing = false;
        EditError = null;
    }

    [RelayCommand]
    private void SaveAccount()
    {
        var input = new AccountProfileInput(EditName, EditCurrency, EditType?.Value ?? AccountType.Current, EditGroup);
        try
        {
            var now = _time.GetUtcNow();
            var saved = _editingId is { } id ? _history.UpdateAccount(id, input, now) : _history.AddAccount(input, now);
            IsEditing = false;
            ErrorMessage = null;
            Message = _editingId is null ? $"Account '{saved.Name}' added. Choose it in the Import Centre when you import its bank sheet." : $"Account '{saved.Name}' saved.";
            Changed();
        }
        catch (AccountRuleException ex)
        {
            EditError = ex.Message;
        }
    }

    [RelayCommand]
    private void MakeDefault(AccountCardViewModel card)
    {
        Try(() => _history.SetDefaultAccount(card.Id, _time.GetUtcNow()), $"'{card.Name}' is now the default account for imports.");
    }

    [RelayCommand]
    private void AskRemove(AccountCardViewModel card) => PendingRemoval = card;

    [RelayCommand]
    private void CancelRemove() => PendingRemoval = null;

    [RelayCommand]
    private void ConfirmRemove()
    {
        if (PendingRemoval is not { } card) return;
        PendingRemoval = null;
        Try(() => _history.RemoveAccount(card.Id, _time.GetUtcNow()), $"Account '{card.Name}' removed.");
    }

    private void Try(Action action, string success)
    {
        try
        {
            action();
            ErrorMessage = null;
            Message = success;
            Changed();
        }
        catch (AccountRuleException ex)
        {
            Message = null;
            ErrorMessage = ex.Message;
        }
    }

    private void Changed()
    {
        Refresh();
        AccountsChanged?.Invoke(this, EventArgs.Empty);
    }
}

public sealed record AccountTypeOption(AccountType Value, string Label)
{
    public override string ToString() => Label;
}

public sealed record AccountFilterOption(string? Key, string Label)
{
    public override string ToString() => Label;
}

public sealed record GroupTotalLine(string Group, string Detail, string Total, string Note);

public sealed record DiscrepancyLine(string Account, string Date, string Text);

public sealed record AccountTransactionLine(string Account, string Date, string ValueDate, string Before, string Cost, string After, string Description, string Source);

/// <summary>One account card on the Account Overview.</summary>
public sealed record AccountCardViewModel(
    long Id,
    string Name,
    string Subtitle,
    string Balance,
    string BalanceNote,
    bool IsReliable,
    bool IsUncertain,
    string Range,
    int Transactions,
    string Warnings,
    bool HasWarnings,
    bool IsDefault,
    bool CanRemove)
{
    public bool CanMakeDefault => !IsDefault;

    public static AccountCardViewModel From(AccountBalanceReport r)
    {
        var a = r.Account;
        var subtitle = string.Join(" · ", new[] { AccountRules.TypeName(a.Type), a.Group, a.Currency, a.IsDefault ? "default for imports" : null }
            .Where(s => !string.IsNullOrEmpty(s)));
        var warnings = new List<string>();
        if (r.Breaks.Count > 0) warnings.Add($"{r.Breaks.Count} gap(s) in the balance");
        if (r.ArithmeticFailures.Count > 0) warnings.Add($"{r.ArithmeticFailures.Count} row(s) that do not add up");
        if (r.DaysWithUnknownOrder.Count > 0) warnings.Add($"{r.DaysWithUnknownOrder.Count} day(s) with unknown order");
        return new AccountCardViewModel(a.Id, a.Name, subtitle,
            r.LatestBalance is { } b ? DutchFormat.Money(b, a.Currency) : "-",
            r.Reliability switch
            {
                BalanceReliability.Reliable => "Latest reliable balance. " + r.Explanation,
                BalanceReliability.Uncertain => "Not certain: " + r.Explanation,
                _ => r.Explanation,
            },
            r.Reliability == BalanceReliability.Reliable, r.Reliability == BalanceReliability.Uncertain,
            r.From is { } f && r.To is { } t ? $"{r.Transactions} transaction(s), {DutchFormat.Date(f)} to {DutchFormat.Date(t)}" : "No transactions yet",
            r.Transactions,
            warnings.Count == 0 ? (r.Transactions > 0 ? "Balances check out." : "") : string.Join(", ", warnings) + ".",
            warnings.Count > 0,
            a.IsDefault,
            !a.IsDefault && r.Transactions == 0);
    }
}
