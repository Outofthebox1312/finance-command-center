using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinanceCommandCenter.Core.Accounts;
using FinanceCommandCenter.Core.Costs;
using FinanceCommandCenter.Core.Formatting;
using FinanceCommandCenter.Core.History;
using FinanceCommandCenter.Core.Import;
using FinanceCommandCenter.Core.Reconciliation;

namespace FinanceCommandCenter.Presentation.ViewModels;

/// <summary>
/// Reconciliation Centre (Phase 5, SPEC §14): suggested and manual matches between bank payments and Costs rows,
/// transfer pairing, cash withdrawals, bank-only and independent rows, match history with undo, the three reporting
/// views and data-integrity checks. Nothing is confirmed without the user. Imported rows are never changed.
/// </summary>
public sealed partial class ReconciliationViewModel : SectionViewModel
{
    public const int MaxListedRows = 300;
    public const int MaxCandidates = 60;
    public const int CandidateDays = 31;
    private readonly IHistoryStore _history;
    private readonly TimeProvider _time;
    private IReadOnlyList<StoredBankRow> _bank = [];
    private IReadOnlyList<StoredCostRow> _costs = [];
    private IReadOnlyList<AccountProfile> _accounts = [];
    private IReadOnlyList<ReconMatch> _matches = [];
    private ReconState _state = ReconState.Build([], [], []);
    private bool _refreshing;

    public ReconciliationViewModel(IHistoryStore history, TimeProvider? time = null) : base("Reconciliation Centre")
    {
        _history = history;
        _time = time ?? TimeProvider.System;
        Refresh();
    }

    public string Description =>
        "Link your bank payments to the detailed rows in your Costs sheet, so nothing is counted twice. " +
        "Suggestions are only proposals: nothing is matched until you confirm it, and every match can be undone. Your imported rows are never changed.";

    public ObservableCollection<PeriodOption> Periods { get; } = [];
    public IReadOnlyList<int> DayWindowOptions { get; } = [2, 4, 7, 14];
    public ObservableCollection<SuggestionLine> Suggestions { get; } = [];
    public ObservableCollection<BankReviewLine> BankToReview { get; } = [];
    public ObservableCollection<CostCandidateLine> CostCandidates { get; } = [];
    public ObservableCollection<TransferCandidateLine> TransferCandidates { get; } = [];
    public ObservableCollection<CostReviewLine> CostsToReview { get; } = [];
    public ObservableCollection<MatchLine> History { get; } = [];
    public ObservableCollection<ReconSummaryLine> SummaryLines { get; } = [];
    public ObservableCollection<SpendingCategoryLine> CategoryLines { get; } = [];
    public ObservableCollection<CheckLine> Checks { get; } = [];

    [ObservableProperty] private string? _message;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string _statusLine = "";
    [ObservableProperty] private bool _isComplete;

    [ObservableProperty] private PeriodOption? _selectedPeriod;
    [ObservableProperty] private int _dayWindow = ReconRules.DefaultDayWindow;
    partial void OnSelectedPeriodChanged(PeriodOption? value) { if (!_refreshing) Fill(); }
    partial void OnDayWindowChanged(int value) { if (!_refreshing) Fill(); }

    // ---- suggestions ----
    [ObservableProperty] private string _suggestionSummary = "";
    [ObservableProperty] private bool _hasSuggestions;
    [ObservableProperty] private int _selectedSuggestionCount;

    // ---- bank payment being reconciled ----
    [ObservableProperty] private string _bankLine = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedBank), nameof(SelectedBankIsWithdrawal))]
    private BankReviewLine? _selectedBank;
    public bool HasSelectedBank => SelectedBank is not null;
    public bool SelectedBankIsWithdrawal => SelectedBank?.Record.Cost < 0m;
    partial void OnSelectedBankChanged(BankReviewLine? value) => FillCandidates();
    [ObservableProperty] private string _candidateSearch = "";
    partial void OnCandidateSearchChanged(string value) => FillCandidates();
    [ObservableProperty] private string _selectedBankTitle = "";
    [ObservableProperty] private string _candidateTotalLine = "";
    [ObservableProperty] private bool _hasCandidates;
    [ObservableProperty] private bool _hasTransferCandidates;
    [ObservableProperty] private string _matchNote = "";

    // ---- Costs rows to review ----
    [ObservableProperty] private string _costsLine = "";
    [ObservableProperty] private int _selectedCostsCount;
    [ObservableProperty] private string _costsSearch = "";
    partial void OnCostsSearchChanged(string value) { if (!_refreshing) FillCostsToReview(); }

    // ---- history, summary, checks ----
    [ObservableProperty] private string _historyLine = "";
    [ObservableProperty] private string _provisionalLine = "";
    [ObservableProperty] private bool _isProvisional;
    [ObservableProperty] private bool _hasCategories;
    [ObservableProperty] private string _checksLine = "";

    public void Refresh()
    {
        _refreshing = true;
        _bank = _history.LoadBank();
        _costs = _history.LoadCosts();
        _accounts = _history.ListAccounts();
        _matches = _history.ListReconMatches();
        _state = ReconState.Build(_bank, _costs, _matches);

        var keep = SelectedPeriod?.Label;
        Periods.Clear();
        Periods.Add(new PeriodOption("All time", null, null));
        var months = _bank.Select(b => b.TransactionDate).Concat(_costs.Select(c => c.Date))
            .Select(d => new DateOnly(d.Year, d.Month, 1)).Distinct().OrderDescending().ToList();
        foreach (var year in months.Select(m => m.Year).Distinct())
            Periods.Add(new PeriodOption(year.ToString(CultureInfo.InvariantCulture), new DateOnly(year, 1, 1), new DateOnly(year, 12, 31)));
        foreach (var m in months)
            Periods.Add(new PeriodOption(m.ToString("MMMM yyyy", CultureInfo.InvariantCulture), m, m.AddMonths(1).AddDays(-1)));
        SelectedPeriod = Periods.FirstOrDefault(p => p.Label == keep) ?? Periods[0];
        _refreshing = false;
        Fill();
    }

    private bool InPeriod(DateOnly d) => SelectedPeriod is not { } p || ((p.From is null || d >= p.From) && (p.To is null || d <= p.To));
    private string AccountName(string key) => _accounts.FirstOrDefault(a => a.Key == key)?.Name ?? key;

    private void Fill()
    {
        FillSuggestions();
        FillBankToReview();
        FillCostsToReview();
        FillHistory();
        FillSummary();
        FillChecks();
    }

    // ---------------- suggestions ----------------
    private void FillSuggestions()
    {
        Suggestions.Clear();
        var all = ReconSuggester.Suggest(_bank, _costs, _state, AccountName, DayWindow);
        foreach (var s in all.Where(s => InPeriod(s.Bank[0].TransactionDate)).Take(MaxListedRows))
        {
            var line = new SuggestionLine(s, AccountName);
            line.SelectionChanged += (_, _) => SelectedSuggestionCount = Suggestions.Count(x => x.IsSelected);
            Suggestions.Add(line);
        }
        HasSuggestions = Suggestions.Count > 0;
        SelectedSuggestionCount = 0;
        var high = Suggestions.Count(s => s.Suggestion.Confidence == SuggestionConfidence.High);
        SuggestionSummary = Suggestions.Count == 0
            ? "No suggestions for this period. Reconcile the remaining rows by hand below, or widen the number of days."
            : $"{Suggestions.Count} suggestion(s), {high} with high confidence. Check each one before confirming; nothing is matched automatically.";
    }

    [RelayCommand]
    private void ConfirmSuggestion(SuggestionLine line) =>
        Save([line.Suggestion.ToRequest()], $"Confirmed: {ReconRules.KindName(line.Suggestion.Kind).ToLowerInvariant()}.");

    [RelayCommand]
    private void DismissSuggestion(SuggestionLine line) =>
        Save([new ReconRequest(ReconKind.Dismissed, line.Suggestion.Bank.Select(b => b.Id).ToList(), line.Suggestion.Costs.Select(c => c.Id).ToList())],
            "Suggestion dismissed. It will not be suggested again (you can undo this in Match history).");

    [RelayCommand]
    private void SelectHighConfidence()
    {
        foreach (var s in Suggestions) s.IsSelected = s.Suggestion.Confidence == SuggestionConfidence.High;
    }

    [RelayCommand]
    private void ConfirmSelectedSuggestions()
    {
        var picked = Suggestions.Where(s => s.IsSelected).Select(s => s.Suggestion.ToRequest()).ToList();
        if (picked.Count == 0) { Fail("Tick the suggestions you want to confirm first."); return; }
        Save(picked, $"{picked.Count} suggestion(s) confirmed.");
    }

    // ---------------- bank payments to review ----------------
    private void FillBankToReview()
    {
        var keep = SelectedBank?.Record.Id;
        BankToReview.Clear();
        var open = _bank.Where(b => _state.NeedsReview(b) && InPeriod(b.TransactionDate))
            .OrderByDescending(b => b.TransactionDate).ThenByDescending(b => b.Id).ToList();
        foreach (var b in open.Take(MaxListedRows)) BankToReview.Add(new BankReviewLine(b, AccountName(b.AccountProfile)));
        BankLine = open.Count switch
        {
            0 => "Every bank payment in this period is reconciled.",
            var n when n > MaxListedRows => $"{n} bank payments to review (newest {MaxListedRows} shown). Select one to reconcile it.",
            var n => $"{n} bank payment(s) to review. Select one to reconcile it.",
        };
        SelectedBank = BankToReview.FirstOrDefault(b => b.Record.Id == keep);
        FillCandidates();
    }

    private void FillCandidates()
    {
        CostCandidates.Clear();
        TransferCandidates.Clear();
        MatchNote = "";
        if (SelectedBank is not { } line)
        {
            SelectedBankTitle = "";
            CandidateTotalLine = "";
            HasCandidates = HasTransferCandidates = false;
            return;
        }
        var b = line.Record;
        SelectedBankTitle = $"{DutchFormat.Date(b.TransactionDate)} · {line.Account} · {DutchFormat.Money(b.Cost, b.Currency)} · {b.Description ?? "(no description)"}";
        var search = CandidateSearch.Trim();
        var candidates = _costs
            .Where(c => _state.NeedsReview(c) && c.Currency == b.Currency && ReconSuggester.DaysApart(b, c) <= CandidateDays)
            .Where(c => search.Length == 0 || c.Description.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                        DutchFormat.Money(c.Cost, c.Currency).Contains(search, StringComparison.Ordinal))
            .OrderBy(c => c.Cost == -b.Cost ? 0 : 1).ThenBy(c => ReconSuggester.DaysApart(b, c)).ThenBy(c => c.Id)
            .Take(MaxCandidates);
        foreach (var c in candidates)
        {
            var cl = new CostCandidateLine(c, ReconSuggester.DaysApart(b, c));
            cl.SelectionChanged += (_, _) => UpdateCandidateTotal();
            CostCandidates.Add(cl);
        }
        HasCandidates = CostCandidates.Count > 0;

        foreach (var t in _bank.Where(x => x.AccountProfile != b.AccountProfile && x.Currency == b.Currency && x.Cost == -b.Cost &&
                                           x.Cost != 0m && !_state.BankDecision.ContainsKey(x.Id) &&
                                           Math.Abs(x.TransactionDate.DayNumber - b.TransactionDate.DayNumber) <= CandidateDays)
                     .OrderBy(x => Math.Abs(x.TransactionDate.DayNumber - b.TransactionDate.DayNumber)).ThenBy(x => x.Id).Take(10))
            TransferCandidates.Add(new TransferCandidateLine(t, AccountName(t.AccountProfile)));
        HasTransferCandidates = TransferCandidates.Count > 0;
        UpdateCandidateTotal();
    }

    private void UpdateCandidateTotal()
    {
        if (SelectedBank is not { } line) return;
        var b = line.Record;
        var picked = CostCandidates.Where(c => c.IsSelected).ToList();
        var total = picked.Sum(c => c.Record.Cost);
        var difference = -b.Cost - total;
        CandidateTotalLine = picked.Count == 0
            ? $"Tick the Costs rows that belong to this payment of {DutchFormat.Money(-b.Cost, b.Currency)}."
            : difference == 0m
                ? $"{picked.Count} row(s) selected: {DutchFormat.Money(total, b.Currency)}. Adds up exactly."
                : $"{picked.Count} row(s) selected: {DutchFormat.Money(total, b.Currency)}. Difference with the bank: {DutchFormat.Money(difference, b.Currency)} " +
                  "(it will be counted as an unexplained difference).";
    }

    [RelayCommand]
    private void MatchSelectedCosts()
    {
        if (SelectedBank is not { } line) { Fail("Select a bank payment first."); return; }
        var ids = CostCandidates.Where(c => c.IsSelected).Select(c => c.Record.Id).ToList();
        Save([new ReconRequest(ReconKind.CostMatch, [line.Record.Id], ids, MatchNote)], "Bank payment matched to its Costs rows.");
    }

    [RelayCommand] private void MarkBankOnly() => MarkSelectedBank(ReconKind.BankOnly);
    [RelayCommand] private void MarkCashToCosts() => MarkSelectedBank(ReconKind.CashToCosts);
    [RelayCommand] private void MarkCashSpent() => MarkSelectedBank(ReconKind.CashSpent);
    [RelayCommand] private void MarkOwnTransfer() => MarkSelectedBank(ReconKind.OwnTransfer);

    private void MarkSelectedBank(ReconKind kind)
    {
        if (SelectedBank is not { } line) { Fail("Select a bank payment first."); return; }
        Save([new ReconRequest(kind, [line.Record.Id], [], MatchNote)], $"Marked as: {ReconRules.KindName(kind).ToLowerInvariant()}.");
    }

    [RelayCommand]
    private void PairTransfer(TransferCandidateLine other)
    {
        if (SelectedBank is not { } line) { Fail("Select a bank payment first."); return; }
        Save([new ReconRequest(ReconKind.TransferPair, [line.Record.Id, other.Record.Id], [], MatchNote)], "Transfer between your accounts paired.");
    }

    // ---------------- Costs rows to review ----------------
    private void FillCostsToReview()
    {
        CostsToReview.Clear();
        var search = CostsSearch.Trim();
        var open = _costs.Where(c => _state.NeedsReview(c) && InPeriod(c.Date))
            .Where(c => search.Length == 0 || c.Description.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                        DutchFormat.Money(c.Cost, c.Currency).Contains(search, StringComparison.Ordinal))
            .OrderByDescending(c => c.Date).ThenByDescending(c => c.Id).ToList();
        foreach (var c in open.Take(MaxListedRows))
        {
            var line = new CostReviewLine(c);
            line.SelectionChanged += (_, _) => SelectedCostsCount = CostsToReview.Count(x => x.IsSelected);
            CostsToReview.Add(line);
        }
        SelectedCostsCount = 0;
        CostsLine = open.Count switch
        {
            0 => search.Length > 0 ? "No Costs rows to review match the search." : "Every Costs row in this period is reconciled.",
            var n when n > MaxListedRows => $"{n} Costs rows to review (newest {MaxListedRows} shown).",
            var n => $"{n} Costs row(s) to review. Match them to a bank payment above, or tick the ones paid outside these accounts (cash, another card, someone else paid).",
        };
    }

    [RelayCommand]
    private void SelectAllCosts()
    {
        var all = !CostsToReview.All(c => c.IsSelected);
        foreach (var c in CostsToReview) c.IsSelected = all;
    }

    [RelayCommand]
    private void MarkIndependent()
    {
        var picked = CostsToReview.Where(c => c.IsSelected).Select(c => new ReconRequest(ReconKind.IndependentCost, [], [c.Record.Id])).ToList();
        if (picked.Count == 0) { Fail("Tick the Costs rows that were paid outside these accounts first."); return; }
        Save(picked, $"{picked.Count} Costs row(s) marked as paid outside these accounts.");
    }

    // ---------------- match history ----------------
    private void FillHistory()
    {
        History.Clear();
        var bank = _bank.ToDictionary(b => b.Id);
        var costs = _costs.ToDictionary(c => c.Id);
        var broken = _state.Broken.Select(m => m.Id).ToHashSet();
        foreach (var m in _matches.OrderByDescending(m => m.ReversedUtc ?? m.CreatedUtc).ThenByDescending(m => m.Id).Take(MaxListedRows))
            History.Add(MatchLine.From(m, bank, costs, broken.Contains(m.Id), AccountName));
        var active = _matches.Count(m => m.IsActive && m.Kind != ReconKind.Dismissed);
        HistoryLine = _matches.Count == 0
            ? "No matches yet. Confirmed matches and decisions appear here, newest first, and can be undone."
            : $"{active} active decision(s); {_matches.Count(m => !m.IsActive)} undone. Undoing keeps the record here and returns the rows to review.";
    }

    [RelayCommand]
    private void Undo(MatchLine line)
    {
        try
        {
            _history.ReverseReconMatch(line.Id, _time.GetUtcNow());
            Succeed($"{line.Kind} undone. The rows are back in the review lists.");
        }
        catch (ReconRuleException ex) { Fail(ex.Message); }
    }

    [RelayCommand]
    private void UndoFromCheck(CheckLine line)
    {
        if (line.MatchId is not { } id) return;
        try
        {
            _history.ReverseReconMatch(id, _time.GetUtcNow());
            Succeed("Match undone.");
        }
        catch (ReconRuleException ex) { Fail(ex.Message); }
    }

    // ---------------- summary ----------------
    private void FillSummary()
    {
        var p = SelectedPeriod;
        var summary = ReconReport.Build(_bank, _costs, _history.LoadSplits(), _state, p?.From, p?.To);
        SummaryLines.Clear();
        foreach (var c in summary.Currencies)
        {
            string M(decimal v) => DutchFormat.Money(v, c.Currency);
            var cur = summary.Currencies.Count > 1 ? $" ({c.Currency})" : "";
            if (c.BankIn != 0m || c.BankOut != 0m)
                SummaryLines.Add(new ReconSummaryLine($"1. Bank movements{cur}", $"In {M(c.BankIn)} · Out {M(c.BankOut)}",
                    c.TransfersBetweenAccounts == 0m ? "Everything that went in and out of your accounts." :
                        $"Includes {M(c.TransfersBetweenAccounts)} moved between your own accounts.", true));
            else
                SummaryLines.Add(new ReconSummaryLine($"1. Bank movements{cur}", "none", $"No bank transactions in {c.Currency} in this period.", true));
            SummaryLines.Add(new ReconSummaryLine($"2. Detailed costs{cur}", M(c.DetailedCosts), "The total of your Costs sheet rows (refunds subtract).", true));
            SummaryLines.Add(new ReconSummaryLine($"3. Confirmed spending{cur}", M(c.ConfirmedSpending) + (c.IsProvisional ? "  (provisional)" : ""),
                "Each amount counted once: matched Costs rows, plus differences, bank-only payments, rows paid outside these accounts and cash counted as spending.", true));
            void Part(string label, decimal v, string note) { if (v != 0m) SummaryLines.Add(new ReconSummaryLine("      " + label, M(v), note, false)); }
            Part("Matched Costs rows", c.FromMatchedCosts, "Your detailed rows, under their categories.");
            Part("Unexplained differences", c.FromDifferences, "Bank payment minus its matched Costs rows (the bank amount wins).");
            Part("Bank-only payments", c.FromBankOnly, "Payments with no detail in Costs.");
            Part("Paid outside these accounts", c.FromIndependentCosts, "Costs rows with no bank payment in the app.");
            Part("Cash counted as spending", c.FromCashSpent, "Withdrawals whose purchases are not in Costs.");
            if (c.NotSpending != 0m)
                SummaryLines.Add(new ReconSummaryLine("      Not counted as spending", M(c.NotSpending),
                    "Transfers between or to your own accounts, and cash whose purchases are in Costs.", false));
        }
        if (summary.Currencies.Count == 0)
            SummaryLines.Add(new ReconSummaryLine("Nothing yet", "", "Import a workbook in the Import Centre first.", true));

        CategoryLines.Clear();
        foreach (var l in summary.Categories.Take(MaxListedRows)) CategoryLines.Add(new SpendingCategoryLine(l.Category, DutchFormat.Money(l.Amount, l.Currency)));
        HasCategories = CategoryLines.Count > 0;

        var open = summary.Currencies.Where(c => c.IsProvisional).ToList();
        IsProvisional = open.Count > 0;
        ProvisionalLine = open.Count == 0
            ? summary.Currencies.Count == 0 ? "" : "Complete: every bank payment and Costs row in this period is reconciled."
            : "Provisional: not reconciled yet, so not in the confirmed total: " + string.Join("; ", open.Select(c => string.Join(" and ",
                new[]
                {
                    c.OpenBank > 0 ? $"{c.OpenBank} bank payment(s) ({DutchFormat.Money(c.OpenBankAmount, c.Currency)})" : null,
                    c.OpenCosts > 0 ? $"{c.OpenCosts} Costs row(s) ({DutchFormat.Money(c.OpenCostsAmount, c.Currency)})" : null,
                }.OfType<string>()))) + ".";

        var openBank = _bank.Count(b => _state.NeedsReview(b) && InPeriod(b.TransactionDate));
        var openCosts = _costs.Count(c => _state.NeedsReview(c) && InPeriod(c.Date));
        IsComplete = openBank == 0 && openCosts == 0 && (_bank.Count > 0 || _costs.Count > 0);
        StatusLine = _bank.Count == 0 && _costs.Count == 0
            ? "Nothing to reconcile yet. Import a workbook in the Import Centre first."
            : IsComplete ? $"{SelectedPeriod?.Label}: everything is reconciled."
            : $"{SelectedPeriod?.Label}: {openBank} bank payment(s) and {openCosts} Costs row(s) still to review · {Suggestions.Count} suggestion(s).";
    }

    // ---------------- checks ----------------
    private void FillChecks()
    {
        Checks.Clear();
        foreach (var c in ReconChecks.Run(_bank, _costs, _accounts, _state)) Checks.Add(new CheckLine(c));
        var warnings = Checks.Count(c => c.IsWarning);
        ChecksLine = Checks.Count == 0 ? "No problems found in your data." : $"{warnings} warning(s) and {Checks.Count - warnings} note(s). Nothing is changed automatically.";
    }

    // ---------------- helpers ----------------
    private void Save(IReadOnlyList<ReconRequest> requests, string success)
    {
        try
        {
            _history.AddReconMatches(requests, _time.GetUtcNow());
            Succeed(success);
        }
        catch (ReconRuleException ex) { Fail(ex.Message); }
    }

    private void Succeed(string message)
    {
        ErrorMessage = null;
        Message = message;
        Refresh();
    }

    private void Fail(string message)
    {
        Message = null;
        ErrorMessage = message;
    }
}

public sealed record PeriodOption(string Label, DateOnly? From, DateOnly? To)
{
    public override string ToString() => Label;
}

internal static class ReconText
{
    public static string Bank(StoredBankRow b, Func<string, string> account) =>
        $"Bank · {DutchFormat.Date(b.TransactionDate)} · {account(b.AccountProfile)} · {DutchFormat.Money(b.Cost, b.Currency)} · {b.Description ?? "(no description)"}";

    public static string Cost(StoredCostRow c) =>
        $"Costs · {DutchFormat.Date(c.Date)} · {DutchFormat.Money(c.Cost, c.Currency)} · {c.Description} · {ReconReport.CategoryLabel(c.EffectiveCategory, c.EffectiveCategories2)}";
}

/// <summary>A suggestion on screen, with a tick box for confirming several at once.</summary>
public sealed partial class SuggestionLine : ObservableObject
{
    public SuggestionLine(ReconSuggestion s, Func<string, string> account)
    {
        Suggestion = s;
        Rows = string.Join("\n", s.Bank.Select(b => ReconText.Bank(b, account)).Concat(s.Costs.Select(ReconText.Cost)));
    }

    public event EventHandler? SelectionChanged;
    public ReconSuggestion Suggestion { get; }
    public string Kind => ReconRules.KindName(Suggestion.Kind);
    public string Confidence => Suggestion.Confidence switch
    {
        SuggestionConfidence.High => "High confidence",
        SuggestionConfidence.Medium => "Medium confidence",
        _ => "Low confidence: check carefully",
    };
    public bool IsHigh => Suggestion.Confidence == SuggestionConfidence.High;
    public string Rows { get; }
    public string Reason => Suggestion.Reason;
    [ObservableProperty] private bool _isSelected;
    partial void OnIsSelectedChanged(bool value) => SelectionChanged?.Invoke(this, EventArgs.Empty);
}

public sealed record BankReviewLine(StoredBankRow Record, string Account)
{
    public string Date => DutchFormat.Date(Record.TransactionDate);
    public string Amount => DutchFormat.Money(Record.Cost, Record.Currency);
    public string Description => Record.Description ?? "(no description)";
}

public sealed partial class CostCandidateLine(StoredCostRow record, int daysApart) : ObservableObject
{
    public event EventHandler? SelectionChanged;
    public StoredCostRow Record { get; } = record;
    public string Date => DutchFormat.Date(Record.Date);
    public string Amount => DutchFormat.Money(Record.Cost, Record.Currency);
    public string Description => Record.Description;
    public string Category => ReconReport.CategoryLabel(Record.EffectiveCategory, Record.EffectiveCategories2);
    public string Distance => daysApart switch { 0 => "same day", 1 => "1 day", _ => $"{daysApart} days" };
    [ObservableProperty] private bool _isSelected;
    partial void OnIsSelectedChanged(bool value) => SelectionChanged?.Invoke(this, EventArgs.Empty);
}

public sealed record TransferCandidateLine(StoredBankRow Record, string Account)
{
    public string Text => $"{DutchFormat.Date(Record.TransactionDate)} · {Account} · {DutchFormat.Money(Record.Cost, Record.Currency)} · {Record.Description ?? "(no description)"}";
}

public sealed partial class CostReviewLine(StoredCostRow record) : ObservableObject
{
    public event EventHandler? SelectionChanged;
    public StoredCostRow Record { get; } = record;
    public string Date => DutchFormat.Date(Record.Date);
    public string Amount => DutchFormat.Money(Record.Cost, Record.Currency);
    public string Description => Record.Description;
    public string Category => ReconReport.CategoryLabel(Record.EffectiveCategory, Record.EffectiveCategories2);
    public string People => string.Join(", ", new[] { Record.Name1, Record.Name2 }.Where(n => n.Length > 0));
    [ObservableProperty] private bool _isSelected;
    partial void OnIsSelectedChanged(bool value) => SelectionChanged?.Invoke(this, EventArgs.Empty);
}

public sealed record MatchLine(long Id, string When, string Kind, string Rows, string Status, bool CanUndo, bool IsBroken)
{
    public static MatchLine From(ReconMatch m, IReadOnlyDictionary<long, StoredBankRow> bank, IReadOnlyDictionary<long, StoredCostRow> costs,
        bool broken, Func<string, string> account)
    {
        var rows = m.BankIds.Select(id => bank.TryGetValue(id, out var b) ? ReconText.Bank(b, account) : "Bank row no longer in history")
            .Concat(m.CostIds.Select(id => costs.TryGetValue(id, out var c) ? ReconText.Cost(c) : "Costs row no longer in history")).ToList();
        if (m.Kind == ReconKind.CostMatch && m.BankIds.Count == 1 && bank.TryGetValue(m.BankIds[0], out var pay) && m.CostIds.All(costs.ContainsKey))
        {
            var difference = -pay.Cost - m.CostIds.Sum(id => costs[id].Cost);
            rows.Add(difference == 0m ? "Adds up exactly." : $"Difference: {DutchFormat.Money(difference, pay.Currency)} (counted as unexplained difference).");
        }
        if (m.Note.Length > 0) rows.Add($"Note: {m.Note}");
        var status = !m.IsActive ? $"Undone {Stamp(m.ReversedUtc!.Value)}" : broken ? "Not counted: a row was rolled back" : m.FromSuggestion ? "Active (from a suggestion)" : "Active";
        return new MatchLine(m.Id, Stamp(m.CreatedUtc), ReconRules.KindName(m.Kind), string.Join("\n", rows), status, m.IsActive, broken);
    }

    private static string Stamp(DateTimeOffset t) => t.ToLocalTime().ToString("dd-MM-yyyy HH:mm", CultureInfo.InvariantCulture);
}

public sealed record ReconSummaryLine(string Label, string Value, string Note, bool IsMain);

public sealed record SpendingCategoryLine(string Category, string Amount);

public sealed record CheckLine(ReconCheck Check)
{
    public bool IsWarning => Check.Severity == CheckSeverity.Warning;
    public string Severity => IsWarning ? "Warning" : "Note";
    public string Text => Check.Text;
    public long? MatchId => Check.MatchId;
    public bool CanUndo => Check.MatchId is not null && IsWarning;
}
