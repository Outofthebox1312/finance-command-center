namespace FinanceCommandCenter.Core.Import;

/// <summary>What kind of value an Excel cell holds (as stored by Excel, before any interpretation).</summary>
public enum CellKind { Empty, Number, Text, DateTime, Boolean, Error }

/// <summary>
/// One cell exactly as read from the workbook. Interpretation (dates, money) happens later in the
/// parsers, so the original value is always preserved.
/// </summary>
public readonly record struct RawCell(CellKind Kind, double Number = 0, string Text = "", DateTime DateTime = default)
{
    public static readonly RawCell Empty = new(CellKind.Empty);

    public static RawCell FromNumber(double n) => new(CellKind.Number, Number: n);
    public static RawCell FromText(string t) => string.IsNullOrEmpty(t) ? Empty : new(CellKind.Text, Text: t);
    public static RawCell FromDate(DateTime d) => new(CellKind.DateTime, DateTime: d);

    public bool IsBlank => Kind == CellKind.Empty || (Kind == CellKind.Text && string.IsNullOrWhiteSpace(Text));

    /// <summary>The original value as text, for display and for storing the source value.</summary>
    public string Original => Kind switch
    {
        CellKind.Empty => "",
        CellKind.Number => Number.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        CellKind.DateTime => DateTime.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
        _ => Text,
    };
}

/// <summary>A non-empty worksheet row. <see cref="RowNumber"/> is Excel's 1-based row number.</summary>
public sealed record RawRow(int RowNumber, IReadOnlyList<RawCell> Cells)
{
    public RawCell this[int columnIndex] => columnIndex < Cells.Count ? Cells[columnIndex] : RawCell.Empty;
    public bool IsBlank => Cells.All(c => c.IsBlank);
}

public sealed record RawSheet(string Name, int Position, IReadOnlyList<RawRow> Rows);

public sealed record RawWorkbook(string FileName, long FileSize, IReadOnlyList<RawSheet> Sheets);
