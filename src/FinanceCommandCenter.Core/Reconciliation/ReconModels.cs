using FinanceCommandCenter.Core.History;
using FinanceCommandCenter.Core.Import;

namespace FinanceCommandCenter.Core.Reconciliation;

/// <summary>
/// What the user decided about one or more history rows in the Reconciliation Centre (SPEC §14, D66–D71).
/// Decisions never change the imported rows; they are stored separately and can be reversed.
/// </summary>
public enum ReconKind
{
    /// <summary>One bank payment = one or more Costs rows (the detailed breakdown). Counted once (FORMULAS.md §H).</summary>
    CostMatch,
    /// <summary>Money moved between two of the user's accounts in the app: an outgoing row paired with an incoming row.</summary>
    TransferPair,
    /// <summary>A bank payment (or refund) that has no Costs detail; the bank amount counts as spending.</summary>
    BankOnly,
    /// <summary>Cash withdrawal whose purchases are recorded as Costs rows: the withdrawal itself is not spending (D66).</summary>
    CashToCosts,
    /// <summary>Cash withdrawal that counts as spending, because the cash purchases are not in the Costs sheet (D66).</summary>
    CashSpent,
    /// <summary>Transfer to or from an own account that is not in the app: neither spending nor income.</summary>
    OwnTransfer,
    /// <summary>A Costs row paid outside the accounts in the app (cash, someone else paid…): counts as spending.</summary>
    IndependentCost,
    /// <summary>A suggestion the user rejected; it is not suggested again. Rows stay "to review".</summary>
    Dismissed,
}

/// <summary>A stored reconciliation decision. <see cref="ReversedUtc"/> is set when the user undoes it (never deleted).</summary>
public sealed record ReconMatch(
    long Id,
    ReconKind Kind,
    IReadOnlyList<long> BankIds,
    IReadOnlyList<long> CostIds,
    string Note,
    bool FromSuggestion,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? ReversedUtc)
{
    public bool IsActive => ReversedUtc is null;
    /// <summary>Same rows, regardless of order: used to recognise a dismissed suggestion.</summary>
    public string RowsKey => ReconRules.RowsKey(BankIds, CostIds);
}

/// <summary>A decision the user is about to confirm.</summary>
public sealed record ReconRequest(ReconKind Kind, IReadOnlyList<long> BankIds, IReadOnlyList<long> CostIds, string Note = "", bool FromSuggestion = false);

/// <summary>A reconciliation change that is not allowed; the message is shown to the user as-is.</summary>
public sealed class ReconRuleException(string message) : Exception(message);

public enum SuggestionConfidence { High, Medium, Low }

/// <summary>A proposed match. Nothing happens until the user confirms it (SPEC §14).</summary>
public sealed record ReconSuggestion(
    ReconKind Kind,
    IReadOnlyList<StoredBankRow> Bank,
    IReadOnlyList<StoredCostRow> Costs,
    SuggestionConfidence Confidence,
    string Reason,
    int Score)
{
    public string RowsKey => ReconRules.RowsKey(Bank.Select(b => b.Id), Costs.Select(c => c.Id));
    public ReconRequest ToRequest() => new(Kind, Bank.Select(b => b.Id).ToList(), Costs.Select(c => c.Id).ToList(), "", FromSuggestion: true);
}

public static class ReconRules
{
    /// <summary>Default number of days a Costs date may lie from the bank date for a suggestion (configurable on screen).</summary>
    public const int DefaultDayWindow = 4;
    public const int MaxNoteLength = 200;

    public static string RowsKey(IEnumerable<long> bankIds, IEnumerable<long> costIds) =>
        "b:" + string.Join(",", bankIds.Order()) + "|c:" + string.Join(",", costIds.Order());

    public static string KindName(ReconKind k) => k switch
    {
        ReconKind.CostMatch => "Matched to Costs",
        ReconKind.TransferPair => "Transfer between your accounts",
        ReconKind.BankOnly => "Bank-only expense",
        ReconKind.CashToCosts => "Cash withdrawal (purchases in Costs)",
        ReconKind.CashSpent => "Cash withdrawal (counted as spending)",
        ReconKind.OwnTransfer => "Transfer to/from own account outside the app",
        ReconKind.IndependentCost => "Paid outside these accounts",
        _ => "Suggestion dismissed",
    };

    /// <summary>
    /// Checks a request against the rows and the decisions already made. Throws <see cref="ReconRuleException"/>.
    /// <paramref name="taken"/> holds every row id already in an active decision (dismissals excluded).
    /// </summary>
    public static ReconRequest Validate(ReconRequest request, IReadOnlyDictionary<long, StoredBankRow> bank,
        IReadOnlyDictionary<long, StoredCostRow> costs, ISet<long> takenBank, ISet<long> takenCosts)
    {
        var bankIds = request.BankIds.Distinct().ToList();
        var costIds = request.CostIds.Distinct().ToList();
        var note = TextValue.Normalize(request.Note);
        if (note.Length > MaxNoteLength) throw new ReconRuleException($"The note is too long (at most {MaxNoteLength} characters).");
        if (!Enum.IsDefined(request.Kind)) throw new ReconRuleException("Unknown kind of match.");
        foreach (var id in bankIds)
            if (!bank.ContainsKey(id)) throw new ReconRuleException("A selected bank transaction no longer exists. Refresh and try again.");
        foreach (var id in costIds)
            if (!costs.ContainsKey(id)) throw new ReconRuleException("A selected Costs row no longer exists. Refresh and try again.");

        if (request.Kind != ReconKind.Dismissed)
        {
            if (bankIds.Any(takenBank.Contains))
                throw new ReconRuleException("A selected bank transaction is already reconciled. Undo that match first in Match history.");
            if (costIds.Any(takenCosts.Contains))
                throw new ReconRuleException("A selected Costs row is already reconciled. Undo that match first in Match history.");
        }

        var b = bankIds.Select(id => bank[id]).ToList();
        var c = costIds.Select(id => costs[id]).ToList();
        switch (request.Kind)
        {
            case ReconKind.CostMatch:
                if (b.Count != 1) throw new ReconRuleException("Choose exactly one bank transaction to match.");
                if (c.Count == 0) throw new ReconRuleException("Tick at least one Costs row to match with the bank transaction.");
                if (c.Any(x => x.Currency != b[0].Currency))
                    throw new ReconRuleException(
                        $"All Costs rows must be in {b[0].Currency}, the currency of the bank account. " +
                        "Rows in other currencies can be matched once exchange rates exist (Phase 6). Mark them as paid outside these accounts for now.");
                break;
            case ReconKind.TransferPair:
                if (b.Count != 2 || c.Count != 0) throw new ReconRuleException("A transfer pairs exactly two bank transactions.");
                if (b[0].AccountProfile == b[1].AccountProfile) throw new ReconRuleException("The two transactions of a transfer must be in different accounts.");
                if (b[0].Currency != b[1].Currency) throw new ReconRuleException("The two transactions of a transfer must be in the same currency.");
                if (b[0].Cost + b[1].Cost != 0m || b[0].Cost == 0m)
                    throw new ReconRuleException("A transfer pairs money going out of one account with the same amount coming into the other.");
                break;
            case ReconKind.BankOnly or ReconKind.OwnTransfer:
                if (b.Count != 1 || c.Count != 0) throw new ReconRuleException("Choose exactly one bank transaction.");
                if (b[0].Cost == 0m) throw new ReconRuleException("This transaction has no movement (0,00).");
                break;
            case ReconKind.CashToCosts or ReconKind.CashSpent:
                if (b.Count != 1 || c.Count != 0) throw new ReconRuleException("Choose exactly one bank transaction.");
                if (b[0].Cost >= 0m) throw new ReconRuleException("A cash withdrawal is money going out of the account (a negative amount).");
                break;
            case ReconKind.IndependentCost:
                if (b.Count != 0 || c.Count != 1) throw new ReconRuleException("Choose exactly one Costs row.");
                break;
            case ReconKind.Dismissed:
                if (b.Count == 0 || b.Count + c.Count < 2) throw new ReconRuleException("Only a suggestion can be dismissed.");
                break;
        }
        return new ReconRequest(request.Kind, bankIds, costIds, note, request.FromSuggestion);
    }
}
