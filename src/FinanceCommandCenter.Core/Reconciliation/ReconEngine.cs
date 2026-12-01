using FinanceCommandCenter.Core.Accounts;
using FinanceCommandCenter.Core.Costs;
using FinanceCommandCenter.Core.Formatting;
using FinanceCommandCenter.Core.History;
using FinanceCommandCenter.Core.Import;

namespace FinanceCommandCenter.Core.Reconciliation;

/// <summary>
/// Which history rows are already reconciled, worked out from the stored decisions (FORMULAS.md §H1).
/// A decision that refers to a row that is no longer active (removed by a rollback) is <see cref="Broken"/>:
/// it is not counted anywhere and its other rows return to "to review" until the user undoes it.
/// </summary>
public sealed class ReconState
{
    private ReconState() { }

    public IReadOnlyDictionary<long, ReconMatch> BankDecision { get; private init; } = new Dictionary<long, ReconMatch>();
    public IReadOnlyDictionary<long, ReconMatch> CostDecision { get; private init; } = new Dictionary<long, ReconMatch>();
    public IReadOnlyList<ReconMatch> Valid { get; private init; } = [];
    public IReadOnlyList<ReconMatch> Broken { get; private init; } = [];
    public IReadOnlySet<string> DismissedKeys { get; private init; } = new HashSet<string>();

    public static ReconState Build(IEnumerable<StoredBankRow> bank, IEnumerable<StoredCostRow> costs, IEnumerable<ReconMatch> matches)
    {
        var bankIds = bank.Select(b => b.Id).ToHashSet();
        var costIds = costs.Select(c => c.Id).ToHashSet();
        var bankDecision = new Dictionary<long, ReconMatch>();
        var costDecision = new Dictionary<long, ReconMatch>();
        var valid = new List<ReconMatch>();
        var broken = new List<ReconMatch>();
        var dismissed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in matches.Where(m => m.IsActive).OrderBy(m => m.Id))
        {
            if (m.Kind == ReconKind.Dismissed) { dismissed.Add(m.RowsKey); continue; }
            if (!m.BankIds.All(bankIds.Contains) || !m.CostIds.All(costIds.Contains)) { broken.Add(m); continue; }
            // The store refuses overlapping decisions; this guard keeps the first one if data was ever inconsistent.
            if (m.BankIds.Any(bankDecision.ContainsKey) || m.CostIds.Any(costDecision.ContainsKey)) { broken.Add(m); continue; }
            foreach (var id in m.BankIds) bankDecision[id] = m;
            foreach (var id in m.CostIds) costDecision[id] = m;
            valid.Add(m);
        }
        return new ReconState { BankDecision = bankDecision, CostDecision = costDecision, Valid = valid, Broken = broken, DismissedKeys = dismissed };
    }

    /// <summary>Outgoing bank rows without a decision need review; incoming rows are income unless matched (§H1).</summary>
    public bool NeedsReview(StoredBankRow b) => b.Cost < 0m && !BankDecision.ContainsKey(b.Id);
    public bool NeedsReview(StoredCostRow c) => !CostDecision.ContainsKey(c.Id);
}

/// <summary>
/// Proposes matches (FORMULAS.md §H2–H4). Pure logic: it never stores anything, and nothing is confirmed
/// without the user (SPEC §14). Every row appears in at most one suggestion.
/// </summary>
public static class ReconSuggester
{
    public const int MaxGroupCandidates = 12;
    public const int MaxGroupSize = 4;

    public static IReadOnlyList<ReconSuggestion> Suggest(IReadOnlyList<StoredBankRow> bank, IReadOnlyList<StoredCostRow> costs,
        ReconState state, Func<string, string> accountName, int dayWindow = ReconRules.DefaultDayWindow)
    {
        var openBank = bank.Where(b => b.Cost != 0m && !state.BankDecision.ContainsKey(b.Id)).ToList();
        var openCosts = costs.Where(c => !state.CostDecision.ContainsKey(c.Id)).ToList();
        var costsByDay = openCosts.ToLookup(c => c.Date);
        var candidates = new List<ReconSuggestion>();

        foreach (var b in openBank)
        {
            var target = -b.Cost;
            var near = new List<(StoredCostRow Row, int Days)>();
            var first = Min(b.TransactionDate, b.ValueDate).AddDays(-dayWindow);
            var last = Max(b.TransactionDate, b.ValueDate).AddDays(dayWindow);
            for (var d = first; d <= last; d = d.AddDays(1))
                foreach (var c in costsByDay[d])
                    if (c.Currency == b.Currency && DaysApart(b, c) <= dayWindow) near.Add((c, DaysApart(b, c)));

            // §H2 one-to-one: the Costs row has exactly the bank amount (expense positive = bank payment negative, D7).
            var singles = near.Where(x => x.Row.Cost == target).ToList();
            foreach (var (c, days) in singles)
            {
                var (bonus, word) = DescriptionBonus(b, [c]);
                candidates.Add(new ReconSuggestion(ReconKind.CostMatch, [b], [c], SuggestionConfidence.Medium,
                    $"Same amount ({DutchFormat.Money(target, b.Currency)}), {DaysText(days)}{WordText(word)}", 100 - 8 * days + bonus));
            }
            if (singles.Count > 0) continue;

            // §H3 one-to-many: 2–4 Costs rows that add up exactly to the bank amount.
            var pool = near.Where(x => Math.Sign(x.Row.Cost) == Math.Sign(target) && Math.Abs(x.Row.Cost) < Math.Abs(target))
                .OrderBy(x => x.Days).ThenBy(x => x.Row.Id).Take(MaxGroupCandidates).ToList();
            var (best, combinations) = BestGroup(pool, target);
            if (best is null) continue;
            var groupRows = best.Select(x => x.Row).OrderBy(r => r.Date).ThenBy(r => r.Id).ToList();
            var maxDays = best.Max(x => x.Days);
            var (gBonus, gWord) = DescriptionBonus(b, groupRows);
            candidates.Add(new ReconSuggestion(ReconKind.CostMatch, [b], groupRows,
                combinations > 1 ? SuggestionConfidence.Low : SuggestionConfidence.Medium,
                $"{groupRows.Count} Costs rows add up exactly to {DutchFormat.Money(target, b.Currency)}, at most {DaysText(maxDays)}{WordText(gWord)}" +
                (combinations > 1 ? $" · {combinations - 1} other combination(s) also add up" : ""),
                60 - 4 * maxDays + gBonus - (combinations > 1 ? 10 : 0)));
        }

        // §H4 transfers: out of one account, the same amount into another account in the same currency.
        var incoming = openBank.Where(b => b.Cost > 0m).ToLookup(b => (b.Currency, b.Cost));
        foreach (var o in openBank.Where(b => b.Cost < 0m))
            foreach (var i in incoming[(o.Currency, -o.Cost)])
            {
                if (i.AccountProfile == o.AccountProfile) continue;
                var days = Math.Abs(i.TransactionDate.DayNumber - o.TransactionDate.DayNumber);
                if (days > dayWindow) continue;
                var mentionsTransfer = $"{o.Description} {i.Description}".Contains("transfer", StringComparison.OrdinalIgnoreCase);
                candidates.Add(new ReconSuggestion(ReconKind.TransferPair, [o, i], [], SuggestionConfidence.Medium,
                    $"{DutchFormat.Money(-o.Cost, o.Currency)} out of {accountName(o.AccountProfile)} and into {accountName(i.AccountProfile)}, {DaysText(days)}",
                    95 - 8 * days + (mentionsTransfer ? 10 : 0)));
            }

        // Greedy assignment: best score first; a row is used by one suggestion only.
        var open = candidates.Where(s => !state.DismissedKeys.Contains(s.RowsKey))
            .OrderByDescending(s => s.Score).ThenBy(s => s.Kind).ThenBy(s => s.RowsKey, StringComparer.Ordinal).ToList();
        var usedBank = new HashSet<long>();
        var usedCosts = new HashSet<long>();
        var result = new List<ReconSuggestion>();
        foreach (var s in open)
        {
            if (s.Bank.Any(b => usedBank.Contains(b.Id)) || s.Costs.Any(c => usedCosts.Contains(c.Id))) continue;
            foreach (var b in s.Bank) usedBank.Add(b.Id);
            foreach (var c in s.Costs) usedCosts.Add(c.Id);
            var competitors = open.Count(o => !ReferenceEquals(o, s) &&
                (o.Bank.Any(b => s.Bank.Any(x => x.Id == b.Id)) || o.Costs.Any(c => s.Costs.Any(x => x.Id == c.Id))));
            result.Add(s with
            {
                Confidence = Confidence(s, competitors),
                Reason = competitors > 0 ? $"{s.Reason} · {competitors} other possible match(es) for these rows" : s.Reason,
            });
        }
        return result.OrderBy(s => s.Confidence).ThenByDescending(s => s.Bank[0].TransactionDate).ThenBy(s => s.Bank[0].Id).ToList();
    }

    /// <summary>Days between a Costs date and the nearer of the bank's transaction date and value date.</summary>
    public static int DaysApart(StoredBankRow b, StoredCostRow c) =>
        Math.Min(Math.Abs(c.Date.DayNumber - b.TransactionDate.DayNumber), Math.Abs(c.Date.DayNumber - b.ValueDate.DayNumber));

    private static SuggestionConfidence Confidence(ReconSuggestion s, int competitors)
    {
        if (s.Confidence == SuggestionConfidence.Low) return SuggestionConfidence.Low;
        if (competitors > 0) return s.Kind == ReconKind.CostMatch && s.Costs.Count > 1 ? SuggestionConfidence.Low : SuggestionConfidence.Medium;
        var days = s.Kind == ReconKind.TransferPair
            ? Math.Abs(s.Bank[0].TransactionDate.DayNumber - s.Bank[1].TransactionDate.DayNumber)
            : s.Costs.Max(c => DaysApart(s.Bank[0], c));
        return s.Kind == ReconKind.CostMatch && s.Costs.Count > 1 ? SuggestionConfidence.Medium
            : days <= 2 ? SuggestionConfidence.High : SuggestionConfidence.Medium;
    }

    /// <summary>The combination of 2–4 rows adding up exactly to the target with the smallest total day distance.</summary>
    private static (List<(StoredCostRow Row, int Days)>? Best, int Combinations) BestGroup(List<(StoredCostRow Row, int Days)> pool, decimal target)
    {
        List<(StoredCostRow, int)>? best = null;
        int bestDistance = int.MaxValue, combinations = 0;
        var current = new List<(StoredCostRow Row, int Days)>();
        void Walk(int start, decimal sum)
        {
            if (current.Count >= 2 && sum == target)
            {
                combinations++;
                var distance = current.Sum(x => x.Days);
                if (distance < bestDistance || (distance == bestDistance && current.Count < best!.Count))
                {
                    bestDistance = distance;
                    best = [.. current];
                }
            }
            if (current.Count == MaxGroupSize) return;
            for (var i = start; i < pool.Count; i++)
            {
                current.Add(pool[i]);
                Walk(i + 1, sum + pool[i].Row.Cost);
                current.RemoveAt(current.Count - 1);
            }
        }
        Walk(0, 0m);
        return (best, combinations);
    }

    private static (int Bonus, string? Word) DescriptionBonus(StoredBankRow b, IEnumerable<StoredCostRow> costs)
    {
        var bankWords = Words(b.Description);
        if (bankWords.Count == 0) return (0, null);
        var shared = costs.SelectMany(c => Words(c.Description)).FirstOrDefault(bankWords.Contains);
        return shared is null ? (0, null) : (10, shared);
    }

    private static HashSet<string> Words(string? text) =>
        TextValue.Normalize(text).ToLowerInvariant()
            .Split([' ', '-', ',', '.', '(', ')', '/', ':', ';', '\''], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length >= 4 && w != "sample").ToHashSet(StringComparer.Ordinal);

    private static string DaysText(int days) => days switch { 0 => "same day", 1 => "1 day apart", _ => $"{days} days apart" };
    private static string WordText(string? word) => word is null ? "" : $" · descriptions share '{word}'";
    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;
    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;
}

/// <summary>Totals for one currency in the selected period (FORMULAS.md §H5–H7). Currencies are never added together (D4).</summary>
public sealed record CurrencySummary(
    string Currency,
    decimal BankIn,
    decimal BankOut,
    decimal TransfersBetweenAccounts,
    decimal DetailedCosts,
    decimal FromMatchedCosts,
    decimal FromDifferences,
    decimal FromBankOnly,
    decimal FromIndependentCosts,
    decimal FromCashSpent,
    decimal NotSpending,
    int OpenBank,
    decimal OpenBankAmount,
    int OpenCosts,
    decimal OpenCostsAmount)
{
    public decimal ConfirmedSpending => FromMatchedCosts + FromDifferences + FromBankOnly + FromIndependentCosts + FromCashSpent;
    /// <summary>SPEC §14: incomplete consolidated results are labelled provisional.</summary>
    public bool IsProvisional => OpenBank > 0 || OpenCosts > 0;
}

public sealed record SpendingLine(string Currency, string Category, decimal Amount);

public sealed record ReconSummary(IReadOnlyList<CurrencySummary> Currencies, IReadOnlyList<SpendingLine> Categories);

/// <summary>The three reporting views of SPEC §14 for a period, without double counting (FORMULAS.md §H5–H7).</summary>
public static class ReconReport
{
    public const string DifferenceCategory = "Unexplained difference (bank payment vs Costs)";
    public const string BankOnlyCategory = "Bank-only (no Costs detail)";
    public const string CashCategory = "Cash (spent)";

    public static ReconSummary Build(IReadOnlyList<StoredBankRow> bank, IReadOnlyList<StoredCostRow> costs,
        IReadOnlyDictionary<long, IReadOnlyList<CostSplit>> splits, ReconState state, DateOnly? from, DateOnly? to)
    {
        bool In(DateOnly d) => (from is null || d >= from) && (to is null || d <= to);
        var costById = costs.ToDictionary(c => c.Id);
        var bankById = bank.ToDictionary(b => b.Id);
        var acc = new Dictionary<string, Acc>(StringComparer.Ordinal);
        Acc For(string currency) => acc.TryGetValue(currency, out var a) ? a : acc[currency] = new Acc();
        var categories = new Dictionary<(string, string), decimal>();
        void AddCategory(string currency, string category, decimal amount) =>
            categories[(currency, category)] = categories.GetValueOrDefault((currency, category)) + amount;
        void AddCost(StoredCostRow c)
        {
            if (splits.TryGetValue(c.Id, out var parts))
                foreach (var p in parts) AddCategory(c.Currency, CategoryLabel(p.Category, p.Categories2), p.Amount);
            else AddCategory(c.Currency, CategoryLabel(c.EffectiveCategory, c.EffectiveCategories2), c.Cost);
        }

        // View 1: bank movements (H5).
        foreach (var b in bank.Where(b => In(b.TransactionDate)))
        {
            var a = For(b.Currency);
            if (b.Cost > 0m) a.BankIn += b.Cost; else a.BankOut += -b.Cost;
            if (b.Cost < 0m && state.BankDecision.TryGetValue(b.Id, out var m) && m.Kind == ReconKind.TransferPair) a.Transfers += -b.Cost;
            if (state.NeedsReview(b)) { a.OpenBank++; a.OpenBankAmount += -b.Cost; }
        }
        // View 2: detailed costs (H6).
        foreach (var c in costs.Where(c => In(c.Date)))
        {
            var a = For(c.Currency);
            a.DetailedCosts += c.Cost;
            if (state.NeedsReview(c)) { a.OpenCosts++; a.OpenCostsAmount += c.Cost; }
        }
        // View 3: confirmed spending, each euro counted once (H7).
        foreach (var m in state.Valid)
        {
            switch (m.Kind)
            {
                case ReconKind.CostMatch:
                {
                    var b = bankById[m.BankIds[0]];
                    if (!In(b.TransactionDate)) break;
                    var rows = m.CostIds.Select(id => costById[id]).ToList();
                    var a = For(b.Currency);
                    var detail = rows.Sum(r => r.Cost);
                    a.FromMatchedCosts += detail;
                    foreach (var r in rows) AddCost(r);
                    var difference = -b.Cost - detail;
                    if (difference != 0m)
                    {
                        a.FromDifferences += difference;
                        AddCategory(b.Currency, DifferenceCategory, difference);
                    }
                    break;
                }
                case ReconKind.IndependentCost:
                {
                    var c = costById[m.CostIds[0]];
                    if (!In(c.Date)) break;
                    For(c.Currency).FromIndependent += c.Cost;
                    AddCost(c);
                    break;
                }
                case ReconKind.BankOnly or ReconKind.CashSpent:
                {
                    var b = bankById[m.BankIds[0]];
                    if (!In(b.TransactionDate)) break;
                    var a = For(b.Currency);
                    if (m.Kind == ReconKind.BankOnly) a.FromBankOnly += -b.Cost; else a.FromCash += -b.Cost;
                    AddCategory(b.Currency, m.Kind == ReconKind.BankOnly ? BankOnlyCategory : CashCategory, -b.Cost);
                    break;
                }
                case ReconKind.CashToCosts or ReconKind.OwnTransfer or ReconKind.TransferPair:
                    foreach (var b in m.BankIds.Select(id => bankById[id]).Where(b => b.Cost < 0m && In(b.TransactionDate)))
                        For(b.Currency).NotSpending += -b.Cost;
                    break;
            }
        }

        var currencies = acc.OrderBy(kv => kv.Key == "EUR" ? 0 : 1).ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => kv.Value.ToSummary(kv.Key)).ToList();
        var lines = categories.Where(kv => kv.Value != 0m)
            .Select(kv => new SpendingLine(kv.Key.Item1, kv.Key.Item2, kv.Value))
            .OrderBy(l => l.Currency == "EUR" ? 0 : 1).ThenBy(l => l.Currency, StringComparer.Ordinal)
            .ThenByDescending(l => l.Amount).ThenBy(l => l.Category, StringComparer.OrdinalIgnoreCase).ToList();
        return new ReconSummary(currencies, lines);
    }

    public static string CategoryLabel(string category, string categories2) =>
        categories2.Length == 0 ? (category.Length == 0 ? "(no category)" : category) : $"{category} / {categories2}";

    private sealed class Acc
    {
        public decimal BankIn, BankOut, Transfers, DetailedCosts, FromMatchedCosts, FromDifferences, FromBankOnly, FromIndependent, FromCash, NotSpending;
        public int OpenBank, OpenCosts;
        public decimal OpenBankAmount, OpenCostsAmount;

        public CurrencySummary ToSummary(string currency) => new(currency, BankIn, BankOut, Transfers, DetailedCosts, FromMatchedCosts,
            FromDifferences, FromBankOnly, FromIndependent, FromCash, NotSpending, OpenBank, OpenBankAmount, OpenCosts, OpenCostsAmount);
    }
}

public enum CheckSeverity { Warning, Info }

/// <summary>A data-integrity finding (FORMULAS.md §H8). <see cref="MatchId"/> is set when the finding can be fixed by undoing a match.</summary>
public sealed record ReconCheck(CheckSeverity Severity, string Text, long? MatchId = null);

public static class ReconChecks
{
    public static IReadOnlyList<ReconCheck> Run(IReadOnlyList<StoredBankRow> bank, IReadOnlyList<StoredCostRow> costs,
        IReadOnlyList<AccountProfile> accounts, ReconState state)
    {
        var checks = new List<ReconCheck>();
        foreach (var m in state.Broken)
            checks.Add(new(CheckSeverity.Warning,
                $"A decision made on {DutchFormat.Date(DateOnly.FromDateTime(m.CreatedUtc.UtcDateTime))} ({ReconRules.KindName(m.Kind)}) refers to a row " +
                "that is no longer in your history (an import was rolled back). It is not counted. Undo it, then reconcile the remaining rows again.", m.Id));

        foreach (var a in accounts)
        {
            var report = AccountBalances.Calculate(a, bank);
            var n = report.Breaks.Count + report.ArithmeticFailures.Count;
            if (n > 0) checks.Add(new(CheckSeverity.Warning, $"{a.Name}: {n} balance warning(s). See Balance checks in Account Overview."));
        }

        var bankById = bank.ToDictionary(b => b.Id);
        var costById = costs.ToDictionary(c => c.Id);
        foreach (var m in state.Valid.Where(m => m.Kind == ReconKind.CostMatch))
        {
            var b = bankById[m.BankIds[0]];
            var detail = m.CostIds.Sum(id => costById[id].Cost);
            var difference = -b.Cost - detail;
            if (difference != 0m)
                checks.Add(new(CheckSeverity.Info,
                    $"Bank payment of {DutchFormat.Date(b.TransactionDate)} ({DutchFormat.Money(-b.Cost, b.Currency)}) and its Costs rows " +
                    $"({DutchFormat.Money(detail, b.Currency)}) differ by {DutchFormat.Money(difference, b.Currency)}. It is counted as an unexplained difference.", m.Id));
        }

        var accountCurrencies = accounts.Select(a => a.Currency).ToHashSet(StringComparer.Ordinal);
        foreach (var g in costs.Where(c => !accountCurrencies.Contains(c.Currency)).GroupBy(c => c.Currency).OrderBy(g => g.Key, StringComparer.Ordinal))
            checks.Add(new(CheckSeverity.Info,
                $"{g.Count()} Costs row(s) are in {g.Key}, and none of your accounts uses {g.Key}. They cannot be matched to a bank payment " +
                "until exchange rates exist (Phase 6); mark them as paid outside these accounts or leave them to review."));

        foreach (var g in bank.GroupBy(b => (b.AccountProfile, b.TransactionDate, b.ValueDate, b.InitialAmount, b.Cost, b.AmountLeft)).Where(g => g.Count() > 1))
            checks.Add(new(CheckSeverity.Warning,
                $"{g.Count()} bank transactions on {DutchFormat.Date(g.Key.TransactionDate)} have identical balances ({DutchFormat.Money(g.Key.Cost, g.First().Currency)}). " +
                "Identical balances twice usually means a double entry. Check your workbook."));

        var sameCosts = costs.GroupBy(c => (c.Date, c.Cost, c.Currency, Text: TextValue.Normalize(c.Description).ToLowerInvariant(), c.Name1, c.Name2))
            .Where(g => g.Count() > 1).ToList();
        if (sameCosts.Count > 0)
        {
            var e = sameCosts.OrderByDescending(g => g.Key.Date).First();
            checks.Add(new(CheckSeverity.Info,
                $"{sameCosts.Count} purchase(s) appear more than once with identical values (for example '{e.First().Description}' on {DutchFormat.Date(e.Key.Date)}). " +
                "Repeat purchases can be real; check them if they should not be there."));
        }
        return checks;
    }
}
