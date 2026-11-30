using ClosedXML.Excel;
using FinanceCommandCenter.Core.Import;
using FinanceCommandCenter.Presentation.Demo;
using FinanceCommandCenter.Tests.Import;

namespace FinanceCommandCenter.Tests.History;

/// <summary>Tiny synthetic workbooks for history tests (made-up values only).</summary>
internal static class HistoryWorkbooks
{
    public sealed record B(string Date, int ValueDate, decimal Before, decimal Cost, string? Description = null)
    {
        public decimal After => Before + Cost;
    }

    public sealed record C(string Date, string Description, decimal Cost, string Category = "Groceries", string Categories2 = "Supermarket",
        string Name1 = "Alex", string Name2 = "", string Currency = "EUR");

    public static ImportPreview Preview(IEnumerable<B> bank, IEnumerable<C> costs, bool bankDescription = true, string file = "month.xlsx",
        BankProfile? profile = null) =>
        ImportAnalyzer.Analyze(Build(bank, costs, bankDescription), file, profile ?? BankProfile.Default, WorkbookFactory.Now);

    public static byte[] Build(IEnumerable<B> bank, IEnumerable<C> costs, bool bankDescription = true, string costsCategories2Header = "Categories 2") =>
        WorkbookFactory.Build(wb =>
        {
            var headers = bankDescription ? SampleWorkbooks.BankHeaders : SampleWorkbooks.BankHeaders[..5];
            var ws = wb.AddWorksheet("account overview");
            for (var c = 0; c < headers.Length; c++) ws.Cell(1, c + 1).Value = headers[c];
            var r = 1;
            foreach (var x in bank)
            {
                r++;
                ws.Cell(r, 1).Value = DateTime.ParseExact(x.Date, "dd-MM-yyyy", null).ToOADate();
                ws.Cell(r, 2).Value = x.ValueDate;
                ws.Cell(r, 3).Value = (double)x.Before;
                ws.Cell(r, 4).Value = (double)x.After;
                ws.Cell(r, 5).Value = (double)x.Cost;
                if (bankDescription && x.Description is not null) ws.Cell(r, 6).Value = x.Description;
            }

            var costHeaders = (string[])SampleWorkbooks.CostsHeaders.Clone();
            costHeaders[3] = costsCategories2Header;
            var cs = wb.AddWorksheet("costs");
            for (var c = 0; c < costHeaders.Length; c++) cs.Cell(1, c + 1).Value = costHeaders[c];
            r = 1;
            foreach (var x in costs)
            {
                r++;
                SampleWorkbooks.SetDate(cs.Cell(r, 1), DateOnly.ParseExact(x.Date, "dd-MM-yyyy"));
                cs.Cell(r, 2).Value = x.Description;
                cs.Cell(r, 3).Value = x.Category;
                cs.Cell(r, 4).Value = x.Categories2;
                cs.Cell(r, 5).Value = (double)x.Cost;
                cs.Cell(r, 6).Value = x.Currency;
                cs.Cell(r, 7).Value = x.Name1;
                cs.Cell(r, 8).Value = x.Name2;
            }
        });

    /// <summary>Three linked bank rows (balances chain correctly).</summary>
    public static readonly B[] ThreeBank =
    [
        new("01-09-2026", 20260901, 1000.00m, 2000.00m, "Salary (sample)"),
        new("02-09-2026", 20260903, 3000.00m, -800.00m, "Rent (sample)"),
        new("05-09-2026", 20260905, 2200.00m, -45.10m, "Energy (sample)"),
    ];

    public static readonly C[] ThreeCosts =
    [
        new("03-09-2026", "Weekly groceries", 54.20m),
        new("04-09-2026", "Coffee", 3.10m, "Leisure", "Going out"),
        new("04-09-2026", "Coffee", 3.10m, "Leisure", "Going out"),
    ];
}
