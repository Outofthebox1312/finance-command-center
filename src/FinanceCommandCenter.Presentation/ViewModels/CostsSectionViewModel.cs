using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinanceCommandCenter.Core.Costs;
using FinanceCommandCenter.Core.Formatting;
using FinanceCommandCenter.Core.History;
using FinanceCommandCenter.Core.Import;

namespace FinanceCommandCenter.Presentation.ViewModels;

/// <summary>
/// Costs (Phase 4, SPEC §9): filter and search purchases, correct categories (one or many at once), tags,
/// splits, categories created in the app and merchant names. Imported Excel values are never changed (D10).
/// </summary>
public sealed partial class CostsSectionViewModel : SectionViewModel
{
    public const int MaxListedRows = 300;
    private const string All = "(all)";
    private readonly IHistoryStore _history;
    private readonly TimeProvider _time;
    private IReadOnlyList<StoredCostRow> _costs = [];
    private IReadOnlyDictionary<long, IReadOnlyList<string>> _tags = new Dictionary<long, IReadOnlyList<string>>();
    private IReadOnlyDictionary<long, IReadOnlyList<CostSplit>> _splits = new Dictionary<long, IReadOnlyList<CostSplit>>();
    private IReadOnlyList<MerchantRule> _merchants = [];
    private bool _refreshing;

    public CostsSectionViewModel(IHistoryStore history, TimeProvider? time = null) : base("Costs")
    {
        _history = history;
        _time = time ?? TimeProvider.System;
        Refresh();
    }

    /// <summary>Raised after a category correction (the import comparison depends on it).</summary>
    public event EventHandler? HistoryChanged;

    public string Description =>
        "Your purchases from the Costs sheet. Correct categories, add tags or split a purchase over several categories. " +
        "The values from Excel are always kept; your changes are stored separately and survive new imports.";

    public ObservableCollection<CostRowViewModel> Rows { get; } = [];
    public ObservableCollection<string> CategoryFilterOptions { get; } = [];
    public ObservableCollection<string> TagFilterOptions { get; } = [];
    public ObservableCollection<string> PersonFilterOptions { get; } = [];
    /// <summary>Suggestions for the category boxes.</summary>
    public ObservableCollection<string> CategoryNames { get; } = [];
    public ObservableCollection<string> SubcategoryNames { get; } = [];
    public ObservableCollection<string> TagNames { get; } = [];
    public ObservableCollection<CategoryLine> Categories { get; } = [];
    public ObservableCollection<MerchantRuleLine> MerchantRules { get; } = [];

    [ObservableProperty] private string _countLine = "";
    [ObservableProperty] private bool _hasRows;
    [ObservableProperty] private string? _message;
    [ObservableProperty] private string? _errorMessage;

    // ---- filters ----
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private string _categoryFilter = All;
    [ObservableProperty] private string _tagFilter = All;
    [ObservableProperty] private string _personFilter = All;
    partial void OnSearchTextChanged(string value) => FillRows();
    partial void OnCategoryFilterChanged(string value) => FillRows();
    partial void OnTagFilterChanged(string value) => FillRows();
    partial void OnPersonFilterChanged(string value) => FillRows();

    // ---- selection and bulk edit ----
    [ObservableProperty] private int _selectedCount;
    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private string _selectionLine = "";
    [ObservableProperty] private string _bulkCategory = "";
    [ObservableProperty] private string _bulkCategories2 = "";
    [ObservableProperty] private string _bulkTag = "";

    // ---- one purchase opened ----
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOpenRow))]
    private CostRowViewModel? _openRow;
    public bool HasOpenRow => OpenRow is not null;
    [ObservableProperty] private string _openTitle = "";
    [ObservableProperty] private string _openExcelLine = "";
    [ObservableProperty] private string _editCategory = "";
    [ObservableProperty] private string _editCategories2 = "";
    [ObservableProperty] private string _newTag = "";
    [ObservableProperty] private string? _openError;
    public ObservableCollection<string> OpenTags { get; } = [];
    public ObservableCollection<SplitPartViewModel> SplitParts { get; } = [];
    [ObservableProperty] private bool _hasSplitParts;
    [ObservableProperty] private string _splitRemainder = "";
    [ObservableProperty] private bool _splitAddsUp;

    // ---- categories and merchants ----
    [ObservableProperty] private string _newCategory = "";
    [ObservableProperty] private string _newCategories2 = "";
    [ObservableProperty] private string _newPattern = "";
    [ObservableProperty] private string _newMerchant = "";
    [ObservableProperty] private bool _hasMerchantRules;

    public void Refresh()
    {
        _refreshing = true;
        _costs = _history.LoadCosts();
        _tags = _history.LoadTags();
        _splits = _history.LoadSplits();
        _merchants = _history.ListMerchantRules();
        var categories = _history.ListCategories();

        Categories.Clear();
        foreach (var c in categories) Categories.Add(new CategoryLine(c.Category, c.Categories2.Length == 0 ? "-" : c.Categories2,
            c.Purchases == 0 ? "not used yet" : $"{c.Purchases} purchase(s)", c.CreatedInApp ? "Created in the app" : ""));
        Reset(CategoryNames, categories.Select(c => c.Category));
        Reset(SubcategoryNames, categories.Select(c => c.Categories2).Where(c => c.Length > 0));
        Reset(TagNames, _tags.Values.SelectMany(t => t));

        MerchantRules.Clear();
        foreach (var m in _merchants)
            MerchantRules.Add(new MerchantRuleLine(m.Id, m.Pattern, m.Merchant, $"{_costs.Count(c => CostRules.MerchantFor(c.Description, [m]) == m.Merchant)} purchase(s)"));
        HasMerchantRules = MerchantRules.Count > 0;

        CategoryFilter = KeepOrAll(CategoryFilterOptions, CategoryNames, CategoryFilter);
        TagFilter = KeepOrAll(TagFilterOptions, TagNames, TagFilter);
        PersonFilter = KeepOrAll(PersonFilterOptions, _costs.SelectMany(c => new[] { c.Name1, c.Name2 }).Where(n => n.Length > 0), PersonFilter);
        _refreshing = false;

        var openId = OpenRow?.Id;
        FillRows();
        if (openId is { } id && Rows.FirstOrDefault(r => r.Id == id) is { } row) Open(row, keepEdits: true); // keep a split being typed
        else if (openId is not null) CloseOpen();
    }

    private static void Reset(ObservableCollection<string> target, IEnumerable<string> values)
    {
        target.Clear();
        foreach (var v in values.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)) target.Add(v);
    }

    private static string KeepOrAll(ObservableCollection<string> options, IEnumerable<string> values, string current)
    {
        options.Clear();
        options.Add(All);
        foreach (var v in values.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)) options.Add(v);
        return options.Contains(current) ? current : All;
    }

    private void FillRows()
    {
        if (_refreshing) return;
        var selected = Rows.Where(r => r.IsSelected).Select(r => r.Id).ToHashSet();
        foreach (var r in Rows) r.SelectionChanged -= OnRowSelectionChanged;
        Rows.Clear();
        var search = SearchText.Trim();
        var matches = _costs.Where(c =>
                (CategoryFilter == All || CategoriesOf(c).Any(k => string.Equals(k, CategoryFilter, StringComparison.OrdinalIgnoreCase))) &&
                (TagFilter == All || TagsOf(c.Id).Contains(TagFilter, StringComparer.OrdinalIgnoreCase)) &&
                (PersonFilter == All || string.Equals(c.Name1, PersonFilter, StringComparison.OrdinalIgnoreCase) || string.Equals(c.Name2, PersonFilter, StringComparison.OrdinalIgnoreCase)) &&
                (search.Length == 0 || Matches(c, search)))
            .OrderByDescending(c => c.Date).ThenByDescending(c => c.Id).ToList();
        foreach (var c in matches.Take(MaxListedRows))
        {
            var row = new CostRowViewModel(c, CostRules.MerchantFor(c.Description, _merchants), TagsOf(c.Id), _splits.GetValueOrDefault(c.Id));
            row.IsSelected = selected.Contains(c.Id);
            row.SelectionChanged += OnRowSelectionChanged;
            Rows.Add(row);
        }
        HasRows = Rows.Count > 0;
        CountLine = _costs.Count == 0 ? "No purchases yet. Import a workbook in the Import Centre."
            : matches.Count == 0 ? "No purchases match the filter."
            : $"{matches.Count} purchase(s) from {DutchFormat.Date(matches.Min(c => c.Date))} to {DutchFormat.Date(matches.Max(c => c.Date))}" +
              (matches.Count > MaxListedRows ? $" (newest {MaxListedRows} shown)." : ".") +
              TotalsText(matches);
        UpdateSelection();
    }

    /// <summary>Total of the listed purchases per currency (never mixing currencies, FORMULAS.md §C1).</summary>
    private static string TotalsText(IReadOnlyList<StoredCostRow> rows) =>
        " Total: " + string.Join(" + ", rows.GroupBy(r => r.Currency).OrderBy(g => g.Key).Select(g => DutchFormat.Money(g.Sum(r => r.Cost), g.Key))) + ".";

    private IReadOnlyList<string> TagsOf(long id) => _tags.GetValueOrDefault(id) ?? [];

    private IEnumerable<string> CategoriesOf(StoredCostRow c) =>
        _splits.TryGetValue(c.Id, out var parts) ? parts.Select(p => p.Category) : [c.EffectiveCategory];

    private bool Matches(StoredCostRow c, string search) =>
        c.Description.Contains(search, StringComparison.OrdinalIgnoreCase) ||
        CostRules.MerchantFor(c.Description, _merchants).Contains(search, StringComparison.OrdinalIgnoreCase) ||
        AccountOverviewViewModel.AmountTexts(c.Cost).Any(t => t.Contains(search, StringComparison.Ordinal));

    private void OnRowSelectionChanged(object? sender, EventArgs e) => UpdateSelection();

    private void UpdateSelection()
    {
        SelectedCount = Rows.Count(r => r.IsSelected);
        HasSelection = SelectedCount > 0;
        SelectionLine = $"{SelectedCount} purchase(s) selected";
    }

    private List<long> SelectedIds() => Rows.Where(r => r.IsSelected).Select(r => r.Id).ToList();

    // ---- selection commands ----
    [RelayCommand]
    private void SelectAllShown()
    {
        foreach (var r in Rows) r.IsSelected = true;
    }

    [RelayCommand]
    private void ClearSelection()
    {
        foreach (var r in Rows) r.IsSelected = false;
    }

    [RelayCommand]
    private void ApplyBulkCategory() =>
        Run(() => _history.SetCategoryOverrides(SelectedIds(), BulkCategory, BulkCategories2, _time.GetUtcNow()),
            $"Category set to '{Label(BulkCategory, BulkCategories2)}' for {SelectedCount} purchase(s).", historyChanged: true);

    [RelayCommand]
    private void ResetSelectedCategories() =>
        Run(() => _history.SetCategoryOverrides(SelectedIds(), null, null, _time.GetUtcNow()),
            $"{SelectedCount} purchase(s) use the category from Excel again.", historyChanged: true);

    [RelayCommand]
    private void AddTagToSelected() =>
        Run(() => _history.AddTag(SelectedIds(), BulkTag, _time.GetUtcNow()), $"Tag '{BulkTag.Trim()}' added to {SelectedCount} purchase(s).");

    [RelayCommand]
    private void RemoveTagFromSelected() =>
        Run(() => _history.RemoveTag(SelectedIds(), BulkTag, _time.GetUtcNow()), $"Tag '{BulkTag.Trim()}' removed from {SelectedCount} purchase(s).");

    // ---- one purchase ----
    [RelayCommand]
    private void OpenPurchase(CostRowViewModel row) => Open(row, keepEdits: false);

    private void Open(CostRowViewModel row, bool keepEdits)
    {
        var c = row.Record;
        OpenRow = row;
        OpenTitle = $"{DutchFormat.Date(c.Date)} · {c.Description} · {DutchFormat.Money(c.Cost, c.Currency)}";
        OpenExcelLine = $"From Excel: {Label(c.Category, c.Categories2)}" +
                        (c.HasOverride ? $". Your correction: {Label(c.EffectiveCategory, c.EffectiveCategories2)}." : ". Not corrected in the app.") +
                        $" Imported by import #{c.BatchId}, row {c.SourceRow}.";
        if (!keepEdits)
        {
            EditCategory = c.EffectiveCategory;
            EditCategories2 = c.EffectiveCategories2;
            NewTag = "";
            OpenError = null;
            SplitParts.Clear();
            foreach (var p in _splits.GetValueOrDefault(c.Id) ?? [])
                AddPart(new SplitPartViewModel(DutchFormat.Money(p.Amount, "").Trim(), p.Category, p.Categories2, p.Note));
            UpdateSplitRemainder();
        }
        OpenTags.Clear();
        foreach (var t in TagsOf(c.Id)) OpenTags.Add(t);
    }

    [RelayCommand]
    private void ClosePurchase() => CloseOpen();

    private void CloseOpen()
    {
        OpenRow = null;
        SplitParts.Clear();
        HasSplitParts = false;
        OpenError = null;
    }

    [RelayCommand]
    private void SaveCategory()
    {
        if (OpenRow is not { } row) return;
        RunOpen(() => _history.SetCategoryOverrides([row.Id], EditCategory, EditCategories2, _time.GetUtcNow()),
            "Category saved.", historyChanged: true);
    }

    [RelayCommand]
    private void UseExcelCategory()
    {
        if (OpenRow is not { } row) return;
        RunOpen(() => _history.SetCategoryOverrides([row.Id], null, null, _time.GetUtcNow()), "The category from Excel is used again.", historyChanged: true,
            after: () => { EditCategory = row.Record.Category; EditCategories2 = row.Record.Categories2; });
    }

    [RelayCommand]
    private void AddTagToOpen()
    {
        if (OpenRow is not { } row) return;
        var tag = NewTag;
        RunOpen(() => _history.AddTag([row.Id], tag, _time.GetUtcNow()), $"Tag '{tag.Trim()}' added.");
    }

    [RelayCommand]
    private void RemoveTagFromOpen(string tag)
    {
        if (OpenRow is not { } row) return;
        RunOpen(() => _history.RemoveTag([row.Id], tag, _time.GetUtcNow()), $"Tag '{tag}' removed.");
    }

    /// <summary>Starts a split with two parts: the whole amount in the current category, and an empty part.</summary>
    [RelayCommand]
    private void StartSplit()
    {
        if (OpenRow is not { } row) return;
        SplitParts.Clear();
        AddPart(new SplitPartViewModel(DutchFormat.Money(row.Record.Cost, "").Trim(), EditCategory, EditCategories2, ""));
        AddPart(new SplitPartViewModel("", "", "", ""));
        UpdateSplitRemainder();
    }

    [RelayCommand]
    private void AddSplitPart()
    {
        AddPart(new SplitPartViewModel("", "", "", ""));
        UpdateSplitRemainder();
    }

    [RelayCommand]
    private void RemoveSplitPart(SplitPartViewModel part)
    {
        part.Changed -= OnPartChanged;
        SplitParts.Remove(part);
        UpdateSplitRemainder();
    }

    private void AddPart(SplitPartViewModel part)
    {
        part.Changed += OnPartChanged;
        SplitParts.Add(part);
    }

    private void OnPartChanged(object? sender, EventArgs e) => UpdateSplitRemainder();

    private void UpdateSplitRemainder()
    {
        HasSplitParts = SplitParts.Count > 0;
        if (OpenRow is not { } row || SplitParts.Count == 0) { SplitRemainder = ""; SplitAddsUp = false; return; }
        var amounts = SplitParts.Select(p => AmountParser.ParseTyped(p.Amount, "Amount")).ToList();
        if (amounts.Any(a => !a.Ok)) { SplitRemainder = "Type an amount for every part, for example 12,50."; SplitAddsUp = false; return; }
        var left = row.Record.Cost - amounts.Sum(a => a.Value);
        SplitAddsUp = left == 0m;
        SplitRemainder = SplitAddsUp ? "The parts add up to the purchase." : $"Still to divide: {DutchFormat.Money(left, row.Record.Currency)}.";
    }

    [RelayCommand]
    private void SaveSplit()
    {
        if (OpenRow is not { } row) return;
        var parts = new List<CostSplit>();
        for (var i = 0; i < SplitParts.Count; i++)
        {
            var p = SplitParts[i];
            var amount = AmountParser.ParseTyped(p.Amount, $"Part {i + 1}");
            if (!amount.Ok) { OpenError = amount.Error; return; }
            parts.Add(new CostSplit(i + 1, amount.Value, p.Category, p.Categories2, p.Note));
        }
        RunOpen(() => _history.SetSplit(row.Id, parts, _time.GetUtcNow()), parts.Count == 0 ? "Split removed." : $"Split into {parts.Count} parts saved.");
    }

    [RelayCommand]
    private void RemoveSplit()
    {
        if (OpenRow is not { } row) return;
        RunOpen(() => _history.SetSplit(row.Id, [], _time.GetUtcNow()), "Split removed.");
    }

    // ---- categories and merchants ----
    [RelayCommand]
    private void CreateCategory() =>
        Run(() => _history.CreateCategory(NewCategory, NewCategories2, _time.GetUtcNow()), $"Category '{Label(NewCategory, NewCategories2)}' created.",
            after: () => { NewCategory = ""; NewCategories2 = ""; });

    [RelayCommand]
    private void AddMerchantRule() =>
        Run(() => _history.AddMerchantRule(NewPattern, NewMerchant, _time.GetUtcNow()),
            $"Descriptions containing '{NewPattern.Trim()}' now show as '{NewMerchant.Trim()}'.",
            after: () => { NewPattern = ""; NewMerchant = ""; });

    [RelayCommand]
    private void RemoveMerchantRule(MerchantRuleLine rule) =>
        Run(() => _history.RemoveMerchantRule(rule.Id, _time.GetUtcNow()), $"Merchant rule '{rule.Pattern}' removed.");

    // ---- helpers ----
    private static string Label(string c, string c2) => TextValue.Normalize(c2).Length == 0 ? TextValue.Normalize(c) : $"{TextValue.Normalize(c)} / {TextValue.Normalize(c2)}";

    private void Run(Action action, string success, bool historyChanged = false, Action? after = null)
    {
        try
        {
            action();
            ErrorMessage = null;
            Message = success;
            after?.Invoke();
            Refresh();
            if (historyChanged) HistoryChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (CostRuleException ex)
        {
            Message = null;
            ErrorMessage = ex.Message;
        }
    }

    private void RunOpen(Action action, string success, bool historyChanged = false, Action? after = null)
    {
        try
        {
            action();
            after?.Invoke();
            OpenError = null;
            ErrorMessage = null;
            Message = success;
            NewTag = "";
            Refresh();
            if (historyChanged) HistoryChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (CostRuleException ex)
        {
            OpenError = ex.Message;
        }
    }
}

/// <summary>One purchase in the list.</summary>
public sealed partial class CostRowViewModel : ObservableObject
{
    public CostRowViewModel(StoredCostRow record, string merchant, IReadOnlyList<string> tags, IReadOnlyList<CostSplit>? split)
    {
        Record = record;
        Merchant = merchant;
        Tags = string.Join(", ", tags);
        IsSplit = split is { Count: > 0 };
        IsCorrected = record.HasOverride;
        Category = IsSplit ? $"Split: {string.Join(", ", split!.Select(p => p.Category).Distinct())}" : record.EffectiveCategory;
        Categories2 = IsSplit ? $"{split!.Count} parts" : record.EffectiveCategories2;
    }

    public event EventHandler? SelectionChanged;
    public StoredCostRow Record { get; }
    public long Id => Record.Id;
    public string Date => DutchFormat.Date(Record.Date);
    public string Description => Record.Description;
    public string Merchant { get; }
    public string Category { get; }
    public string Categories2 { get; }
    public string Cost => DutchFormat.Money(Record.Cost, Record.Currency);
    public string People => string.Join(", ", new[] { Record.Name1, Record.Name2 }.Where(n => n.Length > 0));
    public string Tags { get; }
    public bool IsSplit { get; }
    public bool IsCorrected { get; }
    public string Status => IsSplit ? "Split" : IsCorrected ? "Corrected" : "Excel";

    [ObservableProperty] private bool _isSelected;
    partial void OnIsSelectedChanged(bool value) => SelectionChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>One part while editing a split.</summary>
public sealed partial class SplitPartViewModel(string amount, string category, string categories2, string note) : ObservableObject
{
    public event EventHandler? Changed;
    [ObservableProperty] private string _amount = amount;
    [ObservableProperty] private string _category = category;
    [ObservableProperty] private string _categories2 = categories2;
    [ObservableProperty] private string _note = note;
    partial void OnAmountChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
}

public sealed record CategoryLine(string Category, string Categories2, string Uses, string Source);

public sealed record MerchantRuleLine(long Id, string Pattern, string Merchant, string Uses);
