using FinanceCommandCenter.Core.Import;

namespace FinanceCommandCenter.Core.History;

/// <summary>
/// A bank transaction in the history database. <see cref="Id"/> is the stable internal identifier;
/// it never changes and is never reused. <see cref="BatchId"/>/<see cref="SourceRow"/> say where it came from.
/// </summary>
public sealed record StoredBankRow(
    long Id,
    string AccountProfile,
    string Currency,
    DateOnly TransactionDate,
    DateOnly ValueDate,
    decimal InitialAmount,
    decimal Cost,
    decimal AmountLeft,
    string? Description,
    long BatchId,
    int SourceRow);

/// <summary>
/// A Costs record in the history database. <see cref="Category"/>/<see cref="Categories2"/> hold the values
/// imported from Excel; manual corrections made in the app are kept separately in the override fields (D10).
/// </summary>
public sealed record StoredCostRow(
    long Id,
    DateOnly Date,
    string Description,
    string Category,
    string Categories2,
    decimal Cost,
    string Currency,
    string Name1,
    string Name2,
    string? CategoryOverride,
    string? Categories2Override,
    long BatchId,
    int SourceRow)
{
    public bool HasOverride => CategoryOverride is not null || Categories2Override is not null;
    public string EffectiveCategory => CategoryOverride ?? Category;
    public string EffectiveCategories2 => Categories2Override ?? Categories2;
}

/// <summary>One recorded import (SPEC §8: "Record every import batch").</summary>
public sealed record ImportBatchInfo(
    long Id,
    string FileName,
    long FileSize,
    DateTimeOffset ImportedUtc,
    string AccountProfile,
    int BankAdded,
    int BankUpdated,
    int CostsAdded,
    int CostsUpdated,
    DateTimeOffset? RolledBackUtc)
{
    public bool IsRolledBack => RolledBackUtc is not null;
}

/// <summary>What a rollback did. Changes that were altered again later are left alone and counted.</summary>
public sealed record RollbackResult(long BatchId, int RowsRemoved, int ChangesReverted, int ChangesKeptBecauseChangedLater);

/// <summary>Where a dataset was found the last time an import was approved ("remembered import profile").</summary>
public sealed record RememberedFormat(DatasetKind Kind, string SheetName, int HeaderRowNumber, IReadOnlyDictionary<string, int> ColumnIndexes)
{
    public bool SameAs(SheetDetection d) =>
        d.IsUsable &&
        string.Equals(d.SheetName, SheetName, StringComparison.Ordinal) &&
        d.HeaderRowNumber == HeaderRowNumber &&
        d.ColumnIndexes.Count == ColumnIndexes.Count &&
        d.ColumnIndexes.All(kv => ColumnIndexes.TryGetValue(kv.Key, out var i) && i == kv.Value);
}

/// <summary>Totals shown on screen.</summary>
public sealed record HistoryCounts(int BankRows, int CostRows, int Batches, DateOnly? BankFrom, DateOnly? BankTo, DateOnly? CostsFrom, DateOnly? CostsTo);
