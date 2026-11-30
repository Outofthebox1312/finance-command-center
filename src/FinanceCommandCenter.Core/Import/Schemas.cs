using System.Text;

namespace FinanceCommandCenter.Core.Import;

public enum DatasetKind { Bank, Costs }

/// <param name="Key">Stable internal name.</param>
/// <param name="Header">The exact header in the user's workbook.</param>
/// <param name="Required">Import stops (mapping must be confirmed) if missing.</param>
public sealed record ColumnSpec(string Key, string Header, bool Required);

public sealed record DatasetSchema(DatasetKind Kind, string DisplayName, IReadOnlyList<string> PreferredSheetNames, IReadOnlyList<ColumnSpec> Columns)
{
    public IEnumerable<ColumnSpec> RequiredColumns => Columns.Where(c => c.Required);
}

/// <summary>
/// The exact workbook format (SPEC §2 with D12/D17/D18).
/// Bank sheet "account overview": 5 required columns + Description (expected; warn if missing).
/// Costs sheet "costs" (formerly "Sheet1"): 8 required columns.
/// </summary>
public static class Schemas
{
    public static class BankColumns
    {
        public const string TransactionDate = "TransactionDate";
        public const string ValueDate = "ValueDate";
        public const string InitialAmount = "InitialAmount";
        public const string AmountLeft = "AmountLeft";
        public const string Cost = "Cost";
        public const string Description = "Description";
    }

    public static class CostsColumns
    {
        public const string Date = "Date";
        public const string Description = "Description";
        public const string Category = "Category";
        public const string Categories2 = "Categories2";
        public const string Cost = "Cost";
        public const string Currency = "Currency";
        public const string Name1 = "Name1";
        public const string Name2 = "Name2";
    }

    public static readonly DatasetSchema Bank = new(DatasetKind.Bank, "Account overview", ["account overview"],
    [
        new(BankColumns.TransactionDate, "Transaction Date", true),
        new(BankColumns.ValueDate, "valuedate", true),
        new(BankColumns.InitialAmount, "Initial amount", true),
        new(BankColumns.AmountLeft, "Amount left", true),
        new(BankColumns.Cost, "Cost", true),
        new(BankColumns.Description, "Description", false), // D18: expected 6th column
    ]);

    public static readonly DatasetSchema Costs = new(DatasetKind.Costs, "Costs", ["costs", "Sheet1"],
    [
        new(CostsColumns.Date, "Date", true),
        new(CostsColumns.Description, "Description", true),
        new(CostsColumns.Category, "Category", true),
        new(CostsColumns.Categories2, "Categories 2", true),
        new(CostsColumns.Cost, "Cost", true),
        new(CostsColumns.Currency, "Currency", true),
        new(CostsColumns.Name1, "Name 1", true),
        new(CostsColumns.Name2, "Name 2", true),
    ]);

    public static IReadOnlyList<DatasetSchema> All { get; } = [Bank, Costs];

    /// <summary>
    /// Tolerant header comparison: ignores capitalisation and all whitespace
    /// ("Value Date", " valuedate ", "VALUEDATE" all match "valuedate"). Nothing else is tolerated.
    /// </summary>
    public static string NormalizeHeader(string? header)
    {
        if (string.IsNullOrEmpty(header)) return "";
        var sb = new StringBuilder(header.Length);
        foreach (var ch in header.Normalize(NormalizationForm.FormKC))
            if (!char.IsWhiteSpace(ch)) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    public static bool SheetNameMatches(string sheetName, DatasetSchema schema) =>
        schema.PreferredSheetNames.Any(n => string.Equals(sheetName.Trim(), n, StringComparison.OrdinalIgnoreCase));
}
