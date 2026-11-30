using ClosedXML.Excel;
using FinanceCommandCenter.Core.Import;
using FinanceCommandCenter.Presentation.Demo;

namespace FinanceCommandCenter.Tests.Import;

/// <summary>Builds small synthetic workbooks for tests (made-up values only).</summary>
internal static class WorkbookFactory
{
    public static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    public static byte[] Build(Action<XLWorkbook> fill)
    {
        using var wb = new XLWorkbook();
        fill(wb);
        return SampleWorkbooks.Save(wb);
    }

    public static ImportPreview Analyze(byte[] bytes, string name = "test.xlsx") =>
        ImportAnalyzer.Analyze(bytes, name, BankProfile.Default, Now);

    public static ImportPreview Analyze(Action<XLWorkbook> fill) => Analyze(Build(fill));

    /// <summary>Writes a header row and data rows; each value is written with its natural Excel type.</summary>
    public static IXLWorksheet Sheet(XLWorkbook wb, string name, string[] headers, params object?[][] rows)
    {
        var ws = wb.AddWorksheet(name);
        for (var c = 0; c < headers.Length; c++) ws.Cell(1, c + 1).Value = headers[c];
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                ws.Cell(r + 2, c + 1).Value = rows[r][c] switch
                {
                    null => Blank.Value,
                    string s => s,
                    int i => i,
                    double d => d,
                    decimal m => (double)m,
                    DateTime dt => dt,
                    _ => throw new ArgumentException("unsupported test value"),
                };
        return ws;
    }

    public static void EmptyCosts(XLWorkbook wb) => Sheet(wb, "costs", SampleWorkbooks.CostsHeaders);
}
