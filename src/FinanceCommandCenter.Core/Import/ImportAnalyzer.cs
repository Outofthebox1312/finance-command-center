namespace FinanceCommandCenter.Core.Import;

/// <summary>Counts for one worksheet in the preview (SPEC §8).</summary>
public sealed record DatasetSummary(
    DatasetKind Kind,
    SheetDetection Detection,
    int IncomingRows,
    int ValidRows,
    int InvalidRows,
    int RowsWithWarnings,
    int PossibleDuplicateRows,
    DateOnly? From,
    DateOnly? To);

/// <summary>Remembered header names per dataset (normalised header → column key), confirmed by the user.</summary>
public sealed record HeaderAliases(IReadOnlyDictionary<string, string> Bank, IReadOnlyDictionary<string, string> Costs)
{
    public static HeaderAliases None { get; } = new(new Dictionary<string, string>(), new Dictionary<string, string>());
    public IReadOnlyDictionary<string, string> For(DatasetKind kind) => kind == DatasetKind.Bank ? Bank : Costs;
}

/// <summary>The complete simulation of an import. Nothing is saved by producing it.</summary>
public sealed record ImportPreview(
    string FileName,
    long FileSize,
    DateTimeOffset AnalysedAt,
    BankProfile Profile,
    DatasetSummary Bank,
    DatasetSummary Costs,
    IReadOnlyList<BankRecord> BankRecords,
    IReadOnlyList<CostRecord> CostRecords,
    BalanceCheckResult? Balance,
    IReadOnlyList<ImportIssue> Issues)
{
    /// <summary>True when nothing blocks an import (sheets recognised, no blocking mapping problems).</summary>
    public bool CanProceed =>
        Bank.Detection.Status is DetectionStatus.Recognised or DetectionStatus.NotFound &&
        Costs.Detection.Status is DetectionStatus.Recognised or DetectionStatus.NotFound &&
        (Bank.Detection.IsUsable || Costs.Detection.IsUsable);

    public IEnumerable<ImportIssue> BlockingIssues => Issues.Where(i => i.Severity == IssueSeverity.Error && i.Row is null);
}

/// <summary>
/// The Phase 2 import engine: recognise sheets, read and check every row, run balance checks and
/// in-file duplicate detection, and produce a preview. Pure logic, no storage, no UI.
/// </summary>
public static class ImportAnalyzer
{
    public static ImportPreview Analyze(byte[] content, string fileName, BankProfile profile, DateTimeOffset now, HeaderAliases? aliases = null) =>
        Analyze(ExcelWorkbookReader.Read(content, fileName), profile, now, aliases);

    public static ImportPreview Analyze(RawWorkbook workbook, BankProfile profile, DateTimeOffset now, HeaderAliases? aliases = null)
    {
        var issues = new List<ImportIssue>();
        var bankDetection = SheetDetector.Detect(workbook, Schemas.Bank, aliases?.Bank);
        var costsDetection = SheetDetector.Detect(workbook, Schemas.Costs, aliases?.Costs);
        AddDetectionIssues(bankDetection, issues);
        AddDetectionIssues(costsDetection, issues);

        if (bankDetection.IsUsable && costsDetection.IsUsable && bankDetection.SheetName == costsDetection.SheetName)
            issues.Add(new(IssueSeverity.Error, null, null, null, "The same sheet was recognised as both bank and Costs data."));

        List<BankRecord> bank = [];
        int bankIncoming = 0, bankInvalid = 0, bankWarnings = 0, bankDuplicates = 0;
        BalanceCheckResult? balance = null;
        if (bankDetection.IsUsable)
        {
            var sheet = workbook.Sheets.First(s => s.Name == bankDetection.SheetName);
            bankIncoming = sheet.Rows.Count(r => r.RowNumber > bankDetection.HeaderRowNumber);
            (bank, bankInvalid, bankWarnings) = RowParsers.ParseBank(sheet, bankDetection, issues);
            balance = BalanceChecks.Run(bank, issues);
            bankDuplicates = DuplicateFinder.FindBank(bank, issues);
        }

        List<CostRecord> costs = [];
        int costsIncoming = 0, costsInvalid = 0, costsWarnings = 0, costsDuplicates = 0;
        if (costsDetection.IsUsable)
        {
            var sheet = workbook.Sheets.First(s => s.Name == costsDetection.SheetName);
            costsIncoming = sheet.Rows.Count(r => r.RowNumber > costsDetection.HeaderRowNumber);
            (costs, costsInvalid, costsWarnings) = RowParsers.ParseCosts(sheet, costsDetection, issues);
            costsDuplicates = DuplicateFinder.FindCosts(costs, issues);
            if (costsIncoming == 0)
                issues.Add(new(IssueSeverity.Info, DatasetKind.Costs, null, null, "The Costs sheet has headers but no rows. That is fine."));
        }

        // Count rows with warnings from ALL findings (row checks, balance checks and duplicates).
        int WarnedRows(DatasetKind kind, IEnumerable<int> validRows)
        {
            var valid = validRows.ToHashSet();
            return issues.Where(i => i.Dataset == kind && i.Severity == IssueSeverity.Warning && i.Row is { } r && valid.Contains(r))
                .Select(i => i.Row!.Value).Distinct().Count();
        }
        bankWarnings = WarnedRows(DatasetKind.Bank, bank.Select(r => r.RowNumber));
        costsWarnings = WarnedRows(DatasetKind.Costs, costs.Select(r => r.RowNumber));

        var ordered = issues
            .OrderByDescending(i => i.Severity)
            .ThenBy(i => i.Dataset)
            .ThenBy(i => i.Row ?? 0)
            .ToList();

        return new ImportPreview(workbook.FileName, workbook.FileSize, now, profile,
            new DatasetSummary(DatasetKind.Bank, bankDetection, bankIncoming, bank.Count, bankInvalid, bankWarnings, bankDuplicates,
                bank.Count > 0 ? bank.Min(r => r.TransactionDate) : null, bank.Count > 0 ? bank.Max(r => r.TransactionDate) : null),
            new DatasetSummary(DatasetKind.Costs, costsDetection, costsIncoming, costs.Count, costsInvalid, costsWarnings, costsDuplicates,
                costs.Count > 0 ? costs.Min(r => r.Date) : null, costs.Count > 0 ? costs.Max(r => r.Date) : null),
            bank, costs, balance, ordered);
    }

    private static void AddDetectionIssues(SheetDetection d, List<ImportIssue> issues)
    {
        switch (d.Status)
        {
            case DetectionStatus.Recognised:
                if (!d.MatchedByName)
                    issues.Add(new(IssueSeverity.Info, d.Kind, null, null, d.Explanation));
                if (d.Kind == DatasetKind.Bank && d.MissingOptional.Contains("Description"))
                    issues.Add(new(IssueSeverity.Warning, DatasetKind.Bank, null, "Description",
                        "The bank sheet has no Description column (D18). The import can continue, but rules and matching will have less to go on. Please confirm this is expected."));
                foreach (var extra in d.ExtraHeaders)
                    issues.Add(new(IssueSeverity.Info, d.Kind, null, extra, $"Column '{extra}' is not part of the format and will be ignored."));
                break;
            case DetectionStatus.NotFound:
                issues.Add(new(IssueSeverity.Warning, d.Kind, null, null, d.Explanation));
                break;
            default:
                issues.Add(new(IssueSeverity.Error, d.Kind, null, null, d.Explanation));
                break;
        }
    }
}
