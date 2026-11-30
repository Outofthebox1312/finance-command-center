namespace FinanceCommandCenter.Core.Import;

public enum IssueSeverity { Info, Warning, Error }

/// <summary>A finding shown in the import preview. Messages never leave the device.</summary>
public sealed record ImportIssue(IssueSeverity Severity, DatasetKind? Dataset, int? Row, string? Column, string Message);

/// <summary>
/// A bank row as interpreted (D5): Initial amount = balance before, Cost = signed movement
/// (+ in / − out), Amount left = balance after. <see cref="Original"/> keeps the source cells.
/// </summary>
public sealed record BankRecord(
    int RowNumber,
    DateOnly TransactionDate,
    DateOnly ValueDate,
    decimal InitialAmount,
    decimal Cost,
    decimal AmountLeft,
    string? Description,
    IReadOnlyDictionary<string, string> Original)
{
    /// <summary>Level 1 check (FORMULAS.md §B1): Initial amount + Cost − Amount left.</summary>
    public decimal ArithmeticDifference => InitialAmount + Cost - AmountLeft;
    public bool PassesArithmeticCheck => ArithmeticDifference == 0m;
}

/// <summary>
/// A Costs row (D7): positive Cost = expense, negative = refund. Reporting amount = Cost.
/// </summary>
public sealed record CostRecord(
    int RowNumber,
    DateOnly Date,
    string Description,
    string Category,
    string Categories2,
    decimal Cost,
    string Currency,
    string Name1,
    string Name2,
    IReadOnlyDictionary<string, string> Original)
{
    /// <summary>FORMULAS.md §C1: reporting amount = Cost (positive = spending, refunds reduce spending).</summary>
    public decimal ReportingAmount => Cost;
    public bool IsRefund => Cost < 0;
}

/// <summary>
/// The local account settings for the bank sheet, which has no Account or Currency column (D4).
/// <see cref="AccountName"/> is the account key stored with every bank row; <see cref="Label"/> is what the user sees.
/// </summary>
public sealed record BankProfile(string AccountName, string Currency, string? DisplayName = null)
{
    public string Label => DisplayName ?? AccountName;

    public static BankProfile Default { get; } = new("Main account", "EUR");
}
