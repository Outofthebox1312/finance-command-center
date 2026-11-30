using FinanceCommandCenter.Core.Formatting;
using FinanceCommandCenter.Core.Import;

namespace FinanceCommandCenter.Core.History;

/// <summary>
/// Compares an analysed workbook with the history database and proposes what to do with every row
/// (SPEC §3 steps 5–12, §6, §7; D9, D10, D12, D18, D19). Pure logic: it never changes anything.
/// The rules are documented in FORMULAS.md §E.
/// </summary>
public static class HistoryMatcher
{
    private static readonly RowDecision[] ReviewChange = [RowDecision.KeepExisting, RowDecision.UpdateExisting, RowDecision.Add];

    public static ImportPlan Plan(ImportPreview preview, IHistoryStore store) =>
        Plan(preview, store.LoadBank(), store.LoadCosts(), store.GetRevision());

    public static ImportPlan Plan(ImportPreview preview, IReadOnlyList<StoredBankRow> bankHistory, IReadOnlyList<StoredCostRow> costHistory, long revision)
    {
        var profileRows = bankHistory
            .Where(r => r.AccountProfile == preview.Profile.AccountName && r.Currency == preview.Profile.Currency)
            .ToList();
        var (bank, bankLeft) = MatchBank(preview, profileRows);
        var (costs, costsLeft) = MatchCosts(preview, costHistory);
        return new ImportPlan(preview, revision, bank, costs, bankLeft, costsLeft);
    }

    // ---------------- Bank (SPEC §6, D12, D18) ----------------

    private readonly record struct BankKey(DateOnly Date, DateOnly ValueDate, decimal Initial, decimal Cost, decimal Left);

    private static BankKey KeyOf(BankRecord r) => new(r.TransactionDate, r.ValueDate, r.InitialAmount, r.Cost, r.AmountLeft);
    private static BankKey KeyOf(StoredBankRow r) => new(r.TransactionDate, r.ValueDate, r.InitialAmount, r.Cost, r.AmountLeft);

    private static (List<PlannedBankRow> Rows, int NotInWorkbook) MatchBank(ImportPreview preview, List<StoredBankRow> history)
    {
        var incoming = preview.BankRecords;
        var result = new PlannedBankRow?[incoming.Count];
        var consumed = new HashSet<long>();
        var byKey = history.GroupBy(KeyOf).ToDictionary(g => g.Key, g => g.OrderBy(r => r.Id).ToList());

        StoredBankRow? Take(BankKey key, Func<StoredBankRow, bool> extra)
        {
            if (!byKey.TryGetValue(key, out var list)) return null;
            var hit = list.FirstOrDefault(r => !consumed.Contains(r.Id) && extra(r));
            if (hit is not null) consumed.Add(hit.Id);
            return hit;
        }

        // Pass 1: identical balances AND identical description: previously imported (occurrence-aware 1:1).
        for (var i = 0; i < incoming.Count; i++)
        {
            var r = incoming[i];
            if (Take(KeyOf(r), s => SameText(s.Description, r.Description)) is { } hit)
                result[i] = Fixed(r, hit, MatchKind.PreviouslyImported, "Already in your history.", RowDecision.Skip);
        }

        // Pass 2: identical balances, description differs or is new (D12 fill-in, D18 possible change).
        for (var i = 0; i < incoming.Count; i++)
        {
            if (result[i] is not null) continue;
            var r = incoming[i];
            if (Take(KeyOf(r), _ => true) is not { } hit) continue;
            result[i] = (Empty(hit.Description), Empty(r.Description)) switch
            {
                (_, true) => Fixed(r, hit, MatchKind.PreviouslyImported,
                    "Already in your history (this workbook has no description for it; the stored one is kept).", RowDecision.Skip),
                (true, false) => new PlannedBankRow(r, hit, MatchKind.DescriptionFill,
                    "Already in your history without a description. The workbook now has one: proposed to fill it in (D12).",
                    [RowDecision.UpdateExisting, RowDecision.KeepExisting], RowDecision.UpdateExisting),
                _ => new PlannedBankRow(r, hit, MatchKind.PossibleChange,
                    "Same dates and balances as a stored transaction, but the description is different (D18). Please choose.",
                    ReviewChange, RowDecision.KeepExisting),
            };
        }

        // Pass 3: extra identical copies, then near matches (likely edited rows), then new rows.
        var seenNew = new Dictionary<BankKey, int>();
        var from = preview.Bank.From;
        var to = preview.Bank.To;
        for (var i = 0; i < incoming.Count; i++)
        {
            if (result[i] is not null) continue;
            var r = incoming[i];
            var key = KeyOf(r);
            var inHistory = byKey.TryGetValue(key, out var same) ? same.Count : 0;
            if (inHistory > 0 || seenNew.GetValueOrDefault(key) > 0)
            {
                result[i] = new PlannedBankRow(r, same?.FirstOrDefault(), MatchKind.ExactDuplicate,
                    inHistory > 0
                        ? $"An extra identical copy: your history already has {inHistory} transaction(s) with exactly these dates and balances, and this workbook has more. Identical balances twice usually means a row was entered twice."
                        : "An identical copy of another row in this workbook (same dates and balances). Usually a row entered twice.",
                    [RowDecision.Skip, RowDecision.Add], RowDecision.Skip);
                continue;
            }

            var near = history
                .Where(s => !consumed.Contains(s.Id) && InRange(s.TransactionDate, from, to))
                .Select(s => (Row: s, Score: BankSimilarity(s, r)))
                .Where(x => x.Score >= 3)
                .OrderByDescending(x => x.Score).ThenBy(x => x.Row.Id)
                .FirstOrDefault();
            if (near.Row is not null)
            {
                consumed.Add(near.Row.Id);
                result[i] = new PlannedBankRow(r, near.Row, MatchKind.PossibleChange,
                    $"Looks like a changed version of a stored transaction ({string.Join(", ", BankDifferences(near.Row, r))} differ). Nothing is overwritten unless you choose.",
                    ReviewChange, RowDecision.KeepExisting);
                continue;
            }

            seenNew[key] = seenNew.GetValueOrDefault(key) + 1;
            result[i] = Fixed(r, null, MatchKind.New, "New transaction.", RowDecision.Add);
        }

        return (result.Select(r => r!).ToList(), history.Count(h => !consumed.Contains(h.Id)));
    }

    private static PlannedBankRow Fixed(BankRecord r, StoredBankRow? s, MatchKind kind, string reason, RowDecision d) =>
        new(r, s, kind, reason, [d], d);

    private static int BankSimilarity(StoredBankRow s, BankRecord r) =>
        (s.TransactionDate == r.TransactionDate ? 1 : 0) + (s.ValueDate == r.ValueDate ? 1 : 0) +
        (s.InitialAmount == r.InitialAmount ? 1 : 0) + (s.Cost == r.Cost ? 1 : 0) + (s.AmountLeft == r.AmountLeft ? 1 : 0);

    private static IEnumerable<string> BankDifferences(StoredBankRow s, BankRecord r)
    {
        if (s.TransactionDate != r.TransactionDate) yield return "Transaction Date";
        if (s.ValueDate != r.ValueDate) yield return "valuedate";
        if (s.InitialAmount != r.InitialAmount) yield return "Initial amount";
        if (s.Cost != r.Cost) yield return "Cost";
        if (s.AmountLeft != r.AmountLeft) yield return "Amount left";
    }

    // ---------------- Costs (SPEC §7, D10, D19) ----------------

    private readonly record struct CostKey(DateOnly Date, decimal Cost, string Currency, string Description);

    private static CostKey KeyOf(CostRecord r) => new(r.Date, r.Cost, r.Currency, Fold(r.Description));
    private static CostKey KeyOf(StoredCostRow r) => new(r.Date, r.Cost, r.Currency, Fold(r.Description));

    private static (List<PlannedCostRow> Rows, int NotInWorkbook) MatchCosts(ImportPreview preview, IReadOnlyList<StoredCostRow> history)
    {
        var incoming = preview.CostRecords;
        var result = new PlannedCostRow?[incoming.Count];
        var consumed = new HashSet<long>();
        var byKey = history.GroupBy(KeyOf).ToDictionary(g => g.Key, g => g.OrderBy(r => r.Id).ToList());

        StoredCostRow? Take(CostKey key, Func<StoredCostRow, bool> extra)
        {
            if (!byKey.TryGetValue(key, out var list)) return null;
            var hit = list.FirstOrDefault(r => !consumed.Contains(r.Id) && extra(r));
            if (hit is not null) consumed.Add(hit.Id);
            return hit;
        }

        // Pass 1: identical in every column (the imported categories are compared): previously imported.
        for (var i = 0; i < incoming.Count; i++)
        {
            var r = incoming[i];
            if (Take(KeyOf(r), s => SamePeople(s, r) && SameImportedCategories(s, r)) is { } hit)
                result[i] = FixedCost(r, hit, MatchKind.PreviouslyImported, "Already in your history.", RowDecision.Skip);
        }

        // Pass 2: same purchase and people, categories edited in Excel (D10) or also in the app (D19).
        for (var i = 0; i < incoming.Count; i++)
        {
            if (result[i] is not null) continue;
            var r = incoming[i];
            if (Take(KeyOf(r), s => SamePeople(s, r)) is not { } hit) continue;
            var change = $"Category changed in Excel: {Cats(hit.Category, hit.Categories2)} → {Cats(r.Category, r.Categories2)}.";
            var appAgrees = hit.EffectiveCategory == r.Category && hit.EffectiveCategories2 == r.Categories2;
            result[i] = !hit.HasOverride || appAgrees
                ? new PlannedCostRow(r, hit, MatchKind.CategoryUpdate, change + " Proposed to update it (the old value is kept for rollback).",
                    [RowDecision.UpdateExisting, RowDecision.KeepExisting], RowDecision.UpdateExisting)
                : new PlannedCostRow(r, hit, MatchKind.CategoryConflict,
                    $"{change} You also corrected it in the app to {Cats(hit.EffectiveCategory, hit.EffectiveCategories2)}. Which one should count? (D19)",
                    [RowDecision.KeepAppCategory, RowDecision.UseExcelCategory], RowDecision.KeepAppCategory);
        }

        // Pass 3: same purchase, different people: possibly edited (Name 1/Name 2 are tie-breakers, D10).
        for (var i = 0; i < incoming.Count; i++)
        {
            if (result[i] is not null) continue;
            var r = incoming[i];
            if (Take(KeyOf(r), _ => true) is not { } hit) continue;
            result[i] = new PlannedCostRow(r, hit, MatchKind.PossibleChange,
                "Same date, description and amount as a stored purchase, but Name 1 / Name 2 differ. Please choose.",
                ReviewChange, RowDecision.KeepExisting);
        }

        // Pass 4: one more identical purchase than history holds; near matches; new rows.
        var from = preview.Costs.From;
        var to = preview.Costs.To;
        for (var i = 0; i < incoming.Count; i++)
        {
            if (result[i] is not null) continue;
            var r = incoming[i];
            var inHistory = byKey.TryGetValue(KeyOf(r), out var same) ? same.Count : 0;
            if (inHistory > 0)
            {
                result[i] = new PlannedCostRow(r, same![0], MatchKind.PossibleDuplicate,
                    $"Your history already has {inHistory} identical purchase(s) on this date; this workbook has one more. " +
                    "It is added, because buying the same thing again is real. Choose Skip if it was typed twice.",
                    [RowDecision.Add, RowDecision.Skip], RowDecision.Add);
                continue;
            }

            var near = history
                .Where(s => !consumed.Contains(s.Id) && InRange(s.Date, from, to) && Fold(s.Description) == Fold(r.Description) &&
                            (s.Date == r.Date || (s.Cost == r.Cost && s.Currency == r.Currency && Math.Abs(s.Date.DayNumber - r.Date.DayNumber) <= 31)))
                .OrderBy(s => Math.Abs(s.Date.DayNumber - r.Date.DayNumber)).ThenBy(s => s.Id)
                .FirstOrDefault();
            if (near is not null)
            {
                consumed.Add(near.Id);
                result[i] = new PlannedCostRow(r, near, MatchKind.PossibleChange,
                    $"Looks like a changed version of a stored purchase ({string.Join(", ", CostDifferences(near, r))} differ). Nothing is overwritten unless you choose.",
                    ReviewChange, RowDecision.KeepExisting);
                continue;
            }

            result[i] = FixedCost(r, null, MatchKind.New, "New purchase.", RowDecision.Add);
        }

        return (result.Select(r => r!).ToList(), history.Count(h => !consumed.Contains(h.Id)));
    }

    private static PlannedCostRow FixedCost(CostRecord r, StoredCostRow? s, MatchKind kind, string reason, RowDecision d) =>
        new(r, s, kind, reason, [d], d);

    private static IEnumerable<string> CostDifferences(StoredCostRow s, CostRecord r)
    {
        if (s.Date != r.Date) yield return "Date";
        if (s.Cost != r.Cost) yield return "Cost";
        if (s.Currency != r.Currency) yield return "Currency";
        if (s.Category != r.Category || s.Categories2 != r.Categories2) yield return "Category";
        if (!SamePeople(s, r)) yield return "Name 1/Name 2";
    }

    private static bool SamePeople(StoredCostRow s, CostRecord r) => s.Name1 == r.Name1 && s.Name2 == r.Name2;
    private static bool SameImportedCategories(StoredCostRow s, CostRecord r) => s.Category == r.Category && s.Categories2 == r.Categories2;
    private static string Cats(string a, string b) => b.Length > 0 ? $"'{a} / {b}'" : $"'{a}'";

    // ---------------- shared ----------------

    /// <summary>Text equality for matching (FORMULAS.md A8 + case-insensitive). Original text is stored unchanged.</summary>
    internal static string Fold(string? text) => TextValue.Normalize(text).ToLowerInvariant();
    private static bool Empty(string? text) => string.IsNullOrWhiteSpace(text);
    private static bool SameText(string? a, string? b) => Fold(a) == Fold(b);
    private static bool InRange(DateOnly d, DateOnly? from, DateOnly? to) => from is { } f && to is { } t && d >= f && d <= t;

    /// <summary>Short one-line description of a stored bank row, for side-by-side review.</summary>
    public static string Describe(StoredBankRow s) =>
        $"{DutchFormat.Date(s.TransactionDate)} (value {DutchFormat.Date(s.ValueDate)}) · {DutchFormat.Money(s.InitialAmount, s.Currency)} " +
        $"{(s.Cost < 0 ? "−" : "+")} {DutchFormat.Money(Math.Abs(s.Cost), s.Currency)} = {DutchFormat.Money(s.AmountLeft, s.Currency)}" +
        (string.IsNullOrEmpty(s.Description) ? " · (no description)" : $" · {s.Description}");

    public static string Describe(BankRecord r, string currency) =>
        $"{DutchFormat.Date(r.TransactionDate)} (value {DutchFormat.Date(r.ValueDate)}) · {DutchFormat.Money(r.InitialAmount, currency)} " +
        $"{(r.Cost < 0 ? "−" : "+")} {DutchFormat.Money(Math.Abs(r.Cost), currency)} = {DutchFormat.Money(r.AmountLeft, currency)}" +
        (string.IsNullOrEmpty(r.Description) ? " · (no description)" : $" · {r.Description}");

    public static string Describe(StoredCostRow s) =>
        $"{DutchFormat.Date(s.Date)} · {s.Description} · {DutchFormat.Money(s.Cost, s.Currency)} · {Cats(s.Category, s.Categories2)}" +
        (s.HasOverride ? $" (app: {Cats(s.EffectiveCategory, s.EffectiveCategories2)})" : "") + People(s.Name1, s.Name2);

    public static string Describe(CostRecord r) =>
        $"{DutchFormat.Date(r.Date)} · {r.Description} · {DutchFormat.Money(r.Cost, r.Currency)} · {Cats(r.Category, r.Categories2)}" + People(r.Name1, r.Name2);

    private static string People(string a, string b)
    {
        var names = new[] { a, b }.Where(n => n.Length > 0).ToList();
        return names.Count == 0 ? "" : " · " + string.Join(", ", names);
    }
}
