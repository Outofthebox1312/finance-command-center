using ClosedXML.Excel;

namespace FinanceCommandCenter.Core.Import;

/// <summary>
/// Reads an .xlsx workbook entirely in memory with ClosedXML. Never writes temporary files and never
/// logs cell contents (privacy rule 4). Formula cells contribute their last calculated value.
/// </summary>
public static class ExcelWorkbookReader
{
    /// <summary>Safety limits so a damaged or unexpected file cannot exhaust memory.</summary>
    public const long MaxFileBytes = 50L * 1024 * 1024;
    public const int MaxRowsPerSheet = 200_000;
    public const int MaxColumns = 100;

    public static RawWorkbook Read(byte[] content, string fileName)
    {
        if (content.Length == 0) throw new WorkbookReadException("The file is empty.");
        if (content.Length > MaxFileBytes) throw new WorkbookReadException("The file is larger than 50 MB.");

        XLWorkbook workbook;
        try
        {
            workbook = new XLWorkbook(new MemoryStream(content, writable: false));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Only the error type is reported, never file contents.
            throw new WorkbookReadException($"This file could not be opened as an Excel workbook (.xlsx). ({ex.GetType().Name})");
        }

        using (workbook)
        {
            var sheets = new List<RawSheet>();
            foreach (var ws in workbook.Worksheets)
            {
                var rows = new List<RawRow>();
                var used = ws.RangeUsed(XLCellsUsedOptions.Contents);
                if (used is not null)
                {
                    var lastColumn = Math.Min(used.LastColumn().ColumnNumber(), MaxColumns);
                    foreach (var row in ws.RowsUsed(XLCellsUsedOptions.Contents))
                    {
                        if (rows.Count >= MaxRowsPerSheet)
                            throw new WorkbookReadException($"Sheet '{ws.Name}' has more than {MaxRowsPerSheet:N0} rows.");
                        var cells = new RawCell[lastColumn];
                        for (var c = 1; c <= lastColumn; c++) cells[c - 1] = Convert(row.Cell(c));
                        var raw = new RawRow(row.RowNumber(), cells);
                        if (!raw.IsBlank) rows.Add(raw);
                    }
                }
                sheets.Add(new RawSheet(ws.Name, ws.Position, rows));
            }
            return new RawWorkbook(fileName, content.LongLength, sheets);
        }
    }

    private static RawCell Convert(IXLCell cell)
    {
        XLCellValue value;
        try { value = cell.Value; }
        catch (Exception) { return new RawCell(CellKind.Error, Text: "#VALUE"); }

        return value.Type switch
        {
            XLDataType.Blank => RawCell.Empty,
            XLDataType.Number => RawCell.FromNumber(value.GetNumber()),
            XLDataType.Text => RawCell.FromText(value.GetText()),
            XLDataType.DateTime => RawCell.FromDate(value.GetDateTime()),
            XLDataType.Boolean => new RawCell(CellKind.Boolean, Text: value.GetBoolean() ? "TRUE" : "FALSE"),
            XLDataType.TimeSpan => new RawCell(CellKind.Text, Text: value.GetTimeSpan().ToString()),
            XLDataType.Error => new RawCell(CellKind.Error, Text: value.GetError().ToString()),
            _ => RawCell.Empty,
        };
    }
}

/// <summary>The workbook could not be read at all. The message is safe to show (contains no data).</summary>
public sealed class WorkbookReadException(string message) : Exception(message);
