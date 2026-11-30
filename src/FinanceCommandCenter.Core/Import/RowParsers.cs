namespace FinanceCommandCenter.Core.Import;

/// <summary>Turns raw rows into records. A row with any error is rejected; warnings keep the row.</summary>
internal static class RowParsers
{
    public static (List<BankRecord> Valid, int Invalid, int WithWarnings) ParseBank(RawSheet sheet, SheetDetection d, List<ImportIssue> issues)
    {
        var valid = new List<BankRecord>();
        int invalid = 0, withWarnings = 0;
        var c = d.ColumnIndexes;
        c.TryGetValue(Schemas.BankColumns.Description, out var descIndex);
        var hasDescription = c.ContainsKey(Schemas.BankColumns.Description);

        foreach (var row in sheet.Rows.Where(r => r.RowNumber > d.HeaderRowNumber))
        {
            var rowIssues = new List<ImportIssue>();
            var date = DateParsers.TransactionDate(row[c[Schemas.BankColumns.TransactionDate]]);
            var valueDate = DateParsers.ValueDate(row[c[Schemas.BankColumns.ValueDate]]);
            var initial = AmountParser.Parse(row[c[Schemas.BankColumns.InitialAmount]], "Initial amount");
            var cost = AmountParser.Parse(row[c[Schemas.BankColumns.Cost]], "Cost");
            var left = AmountParser.Parse(row[c[Schemas.BankColumns.AmountLeft]], "Amount left");

            Collect(rowIssues, DatasetKind.Bank, row.RowNumber, "Transaction Date", date.Error, date.Warning);
            Collect(rowIssues, DatasetKind.Bank, row.RowNumber, "valuedate", valueDate.Error, valueDate.Warning);
            Collect(rowIssues, DatasetKind.Bank, row.RowNumber, "Initial amount", initial.Error, initial.Warning);
            Collect(rowIssues, DatasetKind.Bank, row.RowNumber, "Cost", cost.Error, cost.Warning);
            Collect(rowIssues, DatasetKind.Bank, row.RowNumber, "Amount left", left.Error, left.Warning);

            issues.AddRange(rowIssues);
            if (rowIssues.Any(i => i.Severity == IssueSeverity.Error)) { invalid++; continue; }
            if (rowIssues.Count > 0) withWarnings++;

            var description = hasDescription ? TextValue.Normalize(TextValue.Of(row[descIndex])) : null;
            valid.Add(new BankRecord(row.RowNumber, date.Value, valueDate.Value, initial.Value, cost.Value, left.Value,
                hasDescription ? description : null, Originals(row, c)));
        }
        return (valid, invalid, withWarnings);
    }

    public static (List<CostRecord> Valid, int Invalid, int WithWarnings) ParseCosts(RawSheet sheet, SheetDetection d, List<ImportIssue> issues)
    {
        var valid = new List<CostRecord>();
        int invalid = 0, withWarnings = 0;
        var c = d.ColumnIndexes;

        foreach (var row in sheet.Rows.Where(r => r.RowNumber > d.HeaderRowNumber))
        {
            var rowIssues = new List<ImportIssue>();
            var date = DateParsers.CostsDate(row[c[Schemas.CostsColumns.Date]]);
            var cost = AmountParser.Parse(row[c[Schemas.CostsColumns.Cost]], "Cost");
            var currency = CurrencyParser.Parse(row[c[Schemas.CostsColumns.Currency]]);
            var description = TextValue.Normalize(TextValue.Of(row[c[Schemas.CostsColumns.Description]]));
            var category = TextValue.Normalize(TextValue.Of(row[c[Schemas.CostsColumns.Category]]));

            Collect(rowIssues, DatasetKind.Costs, row.RowNumber, "Date", date.Error, date.Warning);
            Collect(rowIssues, DatasetKind.Costs, row.RowNumber, "Cost", cost.Error, cost.Warning);
            Collect(rowIssues, DatasetKind.Costs, row.RowNumber, "Currency", currency.Error, currency.Warning);
            if (description.Length == 0)
                rowIssues.Add(new(IssueSeverity.Warning, DatasetKind.Costs, row.RowNumber, "Description", "Description is empty."));
            if (category.Length == 0)
                rowIssues.Add(new(IssueSeverity.Info, DatasetKind.Costs, row.RowNumber, "Category", "No category (will show as uncategorised)."));
            if (cost.Ok && cost.Value == 0m)
                rowIssues.Add(new(IssueSeverity.Warning, DatasetKind.Costs, row.RowNumber, "Cost", "Cost is 0."));
            if (currency.Ok && currency.Value != "EUR")
                rowIssues.Add(new(IssueSeverity.Info, DatasetKind.Costs, row.RowNumber, "Currency",
                    $"{currency.Value} amount: it needs a manually set exchange rate before it is added to EUR totals (D4)."));

            issues.AddRange(rowIssues);
            if (rowIssues.Any(i => i.Severity == IssueSeverity.Error)) { invalid++; continue; }
            if (rowIssues.Any(i => i.Severity == IssueSeverity.Warning)) withWarnings++;

            valid.Add(new CostRecord(row.RowNumber, date.Value, description, category,
                TextValue.Normalize(TextValue.Of(row[c[Schemas.CostsColumns.Categories2]])), cost.Value, currency.Value,
                TextValue.Normalize(TextValue.Of(row[c[Schemas.CostsColumns.Name1]])),
                TextValue.Normalize(TextValue.Of(row[c[Schemas.CostsColumns.Name2]])), Originals(row, c)));
        }
        return (valid, invalid, withWarnings);
    }

    private static void Collect(List<ImportIssue> list, DatasetKind kind, int row, string column, string? error, string? warning)
    {
        if (error is not null) list.Add(new(IssueSeverity.Error, kind, row, column, error));
        else if (warning is not null) list.Add(new(IssueSeverity.Warning, kind, row, column, warning));
    }

    private static Dictionary<string, string> Originals(RawRow row, IReadOnlyDictionary<string, int> columns) =>
        columns.ToDictionary(kv => kv.Key, kv => row[kv.Value].Original);
}
