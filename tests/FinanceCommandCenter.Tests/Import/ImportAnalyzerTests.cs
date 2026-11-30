using FinanceCommandCenter.Core.Import;
using FinanceCommandCenter.Presentation.Demo;
using static FinanceCommandCenter.Tests.Import.WorkbookFactory;

namespace FinanceCommandCenter.Tests.Import;

public class ImportAnalyzerTests
{
    private static readonly string[] BankH = SampleWorkbooks.BankHeaders;
    private static readonly string[] CostsH = SampleWorkbooks.CostsHeaders;

    [Fact]
    public void Spec_example_row_is_read_with_the_confirmed_meaning() // SPEC §4, D5
    {
        var p = Analyze(wb =>
        {
            Sheet(wb, "account overview", BankH, [44440, 20210911, 3104.25, 3004.25, -100.0, "Example"]);
            EmptyCosts(wb);
        });
        var r = Assert.Single(p.BankRecords);
        Assert.Equal(new DateOnly(2021, 9, 1), r.TransactionDate);
        Assert.Equal(new DateOnly(2021, 9, 11), r.ValueDate);
        Assert.Equal(3104.25m, r.InitialAmount);
        Assert.Equal(-100m, r.Cost);
        Assert.Equal(3004.25m, r.AmountLeft);
        Assert.True(r.PassesArithmeticCheck);
        Assert.Equal("44440", r.Original[Schemas.BankColumns.TransactionDate]); // original kept
        Assert.DoesNotContain(p.Issues, i => i.Message.Contains("value date", StringComparison.OrdinalIgnoreCase) && i.Severity != IssueSeverity.Error); // D6: no offset warnings
        Assert.True(p.CanProceed);
    }

    [Fact]
    public void Clean_sample_has_no_errors_or_warnings()
    {
        var p = Analyze(SampleWorkbooks.Clean());
        Assert.True(p.CanProceed);
        Assert.Equal(DetectionStatus.Recognised, p.Bank.Detection.Status);
        Assert.Equal("account overview", p.Bank.Detection.SheetName);
        Assert.Equal("costs", p.Costs.Detection.SheetName);
        Assert.Equal(p.Bank.IncomingRows, p.Bank.ValidRows);
        Assert.Equal(p.Costs.IncomingRows, p.Costs.ValidRows);
        Assert.Equal(0, p.Balance!.Level1Failed);
        Assert.Empty(p.Balance.ContinuityBreaks);
        Assert.Equal(BalanceOrder.OldestFirst, p.Balance.Order);
        Assert.DoesNotContain(p.Issues, i => i.Severity >= IssueSeverity.Warning);
        // USD row is accepted but flagged for an exchange rate (D4).
        Assert.Contains(p.Issues, i => i.Severity == IssueSeverity.Info && i.Message.Contains("USD"));
        // Refunds are negative and reduce spending (D7).
        Assert.Contains(p.CostRecords, c => c.IsRefund && c.ReportingAmount < 0);
    }

    [Fact]
    public void Empty_costs_sheet_is_valid() // SPEC §23.2
    {
        var p = Analyze(SampleWorkbooks.EmptyCosts());
        Assert.True(p.CanProceed);
        Assert.Equal(DetectionStatus.Recognised, p.Costs.Detection.Status);
        Assert.Equal(0, p.Costs.IncomingRows);
        Assert.Empty(p.CostRecords);
        Assert.DoesNotContain(p.Issues, i => i.Severity == IssueSeverity.Error);
    }

    [Fact]
    public void Renamed_sheets_and_reordered_columns_are_recognised_by_headers() // SPEC §23.10, §23.11
    {
        var p = Analyze(wb =>
        {
            Sheet(wb, "Bank 2026", ["Cost", "Amount left", "Initial amount", "Description", "valuedate", "Transaction Date"],
                [-100.0, 3004.25, 3104.25, "x", 20210911, 44440]);
            Sheet(wb, "My expenses", ["Name 2", "Name 1", "Currency", "Cost", "Categories 2", "Category", "Description", "Date"],
                ["", "Alex", "EUR", 12.5, "Bakery", "Groceries", "Bread", new DateTime(2021, 9, 2)]);
        });
        Assert.True(p.CanProceed);
        Assert.False(p.Bank.Detection.MatchedByName);
        Assert.Equal(-100m, p.BankRecords[0].Cost);
        Assert.Equal(3104.25m, p.BankRecords[0].InitialAmount);
        Assert.Equal("Bread", p.CostRecords[0].Description);
        Assert.Equal(12.5m, p.CostRecords[0].Cost);
        Assert.Contains(p.Issues, i => i.Severity == IssueSeverity.Info && i.Message.Contains("by its column headers"));
    }

    [Fact]
    public void Old_sheet_name_Sheet1_still_works() // D17
    {
        var p = Analyze(wb =>
        {
            Sheet(wb, "account overview", BankH);
            Sheet(wb, "Sheet1", CostsH, [new DateTime(2021, 9, 2), "Bread", "Groceries", "Bakery", 2.5, "EUR", "Alex", ""]);
        });
        Assert.True(p.Costs.Detection.MatchedByName);
        Assert.Single(p.CostRecords);
    }

    [Fact]
    public void Header_spelling_differences_in_spaces_and_capitals_are_tolerated()
    {
        var p = Analyze(wb =>
        {
            Sheet(wb, "account overview", ["TRANSACTION DATE", "Value Date", " initial amount ", "Amount  left", "cost", "description"],
                [44440, 20210911, 3104.25, 3004.25, -100.0, "x"]);
            EmptyCosts(wb);
        });
        Assert.Equal(DetectionStatus.Recognised, p.Bank.Detection.Status);
        Assert.Single(p.BankRecords);
    }

    [Fact]
    public void Missing_required_header_stops_the_import() // SPEC §23.12
    {
        var p = Analyze(SampleWorkbooks.ChangedHeaders());
        Assert.False(p.CanProceed);
        Assert.Equal(DetectionStatus.NeedsMapping, p.Costs.Detection.Status);
        Assert.Contains("Categories 2", p.Costs.Detection.MissingRequired);
        Assert.Contains(p.Issues, i => i.Severity == IssueSeverity.Error && i.Message.Contains("missing columns: Categories 2"));
        Assert.Empty(p.CostRecords); // nothing read from a sheet whose meaning is unconfirmed
    }

    [Fact]
    public void Missing_bank_description_column_warns_but_continues() // D18
    {
        var p = Analyze(wb =>
        {
            Sheet(wb, "account overview", BankH[..5], [44440, 20210911, 3104.25, 3004.25, -100.0]);
            EmptyCosts(wb);
        });
        Assert.True(p.CanProceed);
        Assert.Null(p.BankRecords[0].Description);
        Assert.Contains(p.Issues, i => i.Severity == IssueSeverity.Warning && i.Column == "Description");
    }

    [Fact]
    public void Two_sheets_with_the_same_columns_are_ambiguous_unless_one_has_the_usual_name()
    {
        var withName = Analyze(wb =>
        {
            Sheet(wb, "account overview", BankH);
            Sheet(wb, "copy", BankH);
            EmptyCosts(wb);
        });
        Assert.Equal("account overview", withName.Bank.Detection.SheetName);

        var noName = Analyze(wb =>
        {
            Sheet(wb, "A", BankH);
            Sheet(wb, "B", BankH);
            EmptyCosts(wb);
        });
        Assert.Equal(DetectionStatus.Ambiguous, noName.Bank.Detection.Status);
        Assert.False(noName.CanProceed);
    }

    [Fact]
    public void Invalid_rows_are_listed_and_excluded_while_valid_rows_remain() // SPEC §23.13
    {
        var p = Analyze(wb =>
        {
            Sheet(wb, "account overview", BankH,
                [44440, 20210911, 100.0, 90.0, -10.0, "ok"],
                ["31/02/2021", 20210911, 90.0, 80.0, -10.0, "bad date"],
                [44442, 20210913, 80.0, 70.0, "ten", "bad amount"]);
            EmptyCosts(wb);
        });
        Assert.Equal(3, p.Bank.IncomingRows);
        Assert.Equal(1, p.Bank.ValidRows);
        Assert.Equal(2, p.Bank.InvalidRows);
        Assert.Contains(p.Issues, i => i.Severity == IssueSeverity.Error && i.Row == 3 && i.Column == "Transaction Date");
        Assert.Contains(p.Issues, i => i.Severity == IssueSeverity.Error && i.Row == 4 && i.Column == "Cost");
    }

    [Fact]
    public void Level_1_arithmetic_mismatch_is_flagged_not_corrected() // SPEC §23.16
    {
        var p = Analyze(wb =>
        {
            Sheet(wb, "account overview", BankH, [44440, 20210911, 3104.25, 3014.25, -100.0, "x"]);
            EmptyCosts(wb);
        });
        var r = Assert.Single(p.BankRecords);
        Assert.Equal(3014.25m, r.AmountLeft); // original kept
        Assert.Equal(-10m, r.ArithmeticDifference);
        Assert.Equal(1, p.Balance!.Level1Failed);
        Assert.Contains(p.Issues, i => i.Message.StartsWith("Level 1") && i.Row == 2);
        Assert.Equal(1, p.Bank.RowsWithWarnings); // balance findings count as row warnings
    }

    [Fact]
    public void Level_2_detects_order_and_breaks()
    {
        object?[] Row(int day, double before, double cost) => [44440 + day, 20210901 + day, before, before + cost, cost, "x"];

        var oldestFirst = Analyze(wb =>
        {
            Sheet(wb, "account overview", BankH, Row(0, 100, -10), Row(1, 90, -10), Row(2, 50, -10)); // 80 -> 50 break
            EmptyCosts(wb);
        });
        Assert.Equal(BalanceOrder.OldestFirst, oldestFirst.Balance!.Order);
        var brk = Assert.Single(oldestFirst.Balance.ContinuityBreaks);
        Assert.Equal((3, 4, -30m), brk);

        var newestFirst = Analyze(wb =>
        {
            Sheet(wb, "account overview", BankH, Row(2, 80, -10), Row(1, 90, -10), Row(0, 100, -10));
            EmptyCosts(wb);
        });
        Assert.Equal(BalanceOrder.NewestFirst, newestFirst.Balance!.Order);
        Assert.Empty(newestFirst.Balance.ContinuityBreaks);
    }

    [Fact]
    public void Identical_rows_within_the_workbook_are_flagged_and_all_kept() // SPEC §23.7
    {
        var p = Analyze(wb =>
        {
            Sheet(wb, "account overview", BankH, [44440, 20210911, 100.0, 90.0, -10.0, "x"], [44440, 20210911, 100.0, 90.0, -10.0, "x"]);
            Sheet(wb, "costs", CostsH,
                [new DateTime(2021, 9, 2), "Coffee", "Leisure", "Cafe", 3.0, "EUR", "Alex", ""],
                [new DateTime(2021, 9, 2), "  coffee ", "Leisure", "Cafe", 3.0, "EUR", "Alex", ""]);
        });
        Assert.Equal(2, p.BankRecords.Count);
        Assert.Equal(2, p.CostRecords.Count);
        Assert.Equal(2, p.Bank.PossibleDuplicateRows);
        Assert.Equal(2, p.Costs.PossibleDuplicateRows);
        Assert.Equal("coffee", p.CostRecords[1].Description); // whitespace normalised for comparing
        Assert.Equal("  coffee ", p.CostRecords[1].Original[Schemas.CostsColumns.Description]); // original preserved
    }

    [Fact]
    public void Problem_sample_shows_every_kind_of_finding()
    {
        var p = Analyze(SampleWorkbooks.WithProblems());
        Assert.True(p.CanProceed); // problems are row-level; the format itself is recognised
        Assert.False(p.Bank.Detection.MatchedByName);
        Assert.Contains(p.Issues, i => i.Column == "Description" && i.Dataset == DatasetKind.Bank);       // D18
        Assert.Contains(p.Issues, i => i.Message.Contains("YYYYMMDD"));                                   // date rule
        Assert.Contains(p.Issues, i => i.Message.StartsWith("Level 1"));
        Assert.Contains(p.Issues, i => i.Message.StartsWith("Level 2"));
        Assert.Contains(p.Issues, i => i.Message.StartsWith("Possible duplicate"));
        Assert.Contains(p.Issues, i => i.Message.Contains("not a clear amount"));
        Assert.Contains(p.Issues, i => i.Message.Contains("three-letter"));
        Assert.Contains(p.Issues, i => i.Message.Contains("Identical purchases"));
        Assert.Contains(p.Issues, i => i.Column == "Notes" && i.Severity == IssueSeverity.Info);
        Assert.True(p.Bank.InvalidRows >= 2);
        Assert.True(p.Costs.InvalidRows >= 3);
    }

    [Fact]
    public void Multiple_currencies_are_kept_separate() // SPEC §23.17
    {
        var p = Analyze(wb =>
        {
            Sheet(wb, "account overview", BankH);
            Sheet(wb, "costs", CostsH,
                [new DateTime(2021, 9, 2), "Hotel", "Travel", "Hotel", 100.0, "USD", "Alex", ""],
                [new DateTime(2021, 9, 2), "Lunch", "Food", "Lunch", 10.0, "EUR", "Alex", ""]);
        });
        Assert.Equal(["USD", "EUR"], p.CostRecords.Select(c => c.Currency));
        Assert.Contains(p.Issues, i => i.Message.Contains("exchange rate"));
    }

    [Fact]
    public void Not_an_excel_file_gives_a_clear_error()
    {
        var ex = Assert.Throws<WorkbookReadException>(() => Analyze("not a workbook"u8.ToArray(), "notes.txt"));
        Assert.Contains("could not be opened", ex.Message);
    }

    [Fact]
    public void Workbook_without_either_dataset_cannot_proceed()
    {
        var p = Analyze(wb => Sheet(wb, "Shopping list", ["Item", "Qty"], ["Apples", 3]));
        Assert.False(p.CanProceed);
        Assert.Equal(DetectionStatus.NotFound, p.Bank.Detection.Status);
        Assert.Equal(DetectionStatus.NotFound, p.Costs.Detection.Status);
    }
}
