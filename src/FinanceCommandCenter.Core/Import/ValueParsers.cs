using System.Globalization;
using System.Text.RegularExpressions;

namespace FinanceCommandCenter.Core.Import;

/// <summary>Result of interpreting one cell: a value, or an error; optionally with a warning to show in the preview.</summary>
public readonly record struct Parsed<T>(bool Ok, T Value, string? Error, string? Warning)
{
    public static Parsed<T> Success(T value, string? warning = null) => new(true, value, null, warning);
    public static Parsed<T> Fail(string error) => new(false, default!, error, null);
}

/// <summary>
/// Date interpretation (SPEC §5, D6, D8). Each column has its own rules; ambiguous values are rejected,
/// never guessed. All rules are documented in docs/FORMULAS.md.
/// </summary>
public static partial class DateParsers
{
    /// <summary>Excel serials accepted as dates: 1990-01-01 (32874) to 2100-12-31 (73415).</summary>
    public const int MinSerial = 32874, MaxSerial = 73415;

    [GeneratedRegex(@"^(\d{2})-(\d{2})-(\d{4})$")] private static partial Regex DutchDate();
    [GeneratedRegex(@"^(\d{4})-(\d{2})-(\d{2})$")] private static partial Regex IsoDate();
    [GeneratedRegex(@"^\d{8}$")] private static partial Regex EightDigits();

    /// <summary>Bank "Transaction Date": an Excel date, or an Excel date serial (44440 = 01-09-2021).</summary>
    public static Parsed<DateOnly> TransactionDate(RawCell cell) => cell.Kind switch
    {
        CellKind.DateTime => DateOnly.FromDateTime(cell.DateTime) is var d ? Parsed<DateOnly>.Success(d, TimeWarning(cell.DateTime)) : default,
        CellKind.Number when IsYyyyMmDd(cell.Number) =>
            Parsed<DateOnly>.Fail($"'{cell.Original}' looks like a YYYYMMDD value date, but Transaction Date must be an Excel date."),
        CellKind.Number => FromSerial(cell.Number),
        CellKind.Text => FromStrictText(cell.Text, allowIso: true),
        CellKind.Empty => Parsed<DateOnly>.Fail("Transaction Date is empty."),
        _ => Parsed<DateOnly>.Fail($"'{cell.Original}' is not a date."),
    };

    /// <summary>Bank "valuedate": an eight-digit YYYYMMDD number (20210911 = 11-09-2021) or a real Excel date.</summary>
    public static Parsed<DateOnly> ValueDate(RawCell cell)
    {
        switch (cell.Kind)
        {
            case CellKind.DateTime:
                return Parsed<DateOnly>.Success(DateOnly.FromDateTime(cell.DateTime), TimeWarning(cell.DateTime));
            case CellKind.Number:
                if (cell.Number != Math.Floor(cell.Number) || !IsYyyyMmDd(cell.Number))
                    return Parsed<DateOnly>.Fail($"'{cell.Original}' is not a YYYYMMDD value date (for example 20210911).");
                return FromYyyyMmDd(((long)cell.Number).ToString(CultureInfo.InvariantCulture), fromText: false);
            case CellKind.Text:
                var t = cell.Text.Trim();
                return EightDigits().IsMatch(t)
                    ? FromYyyyMmDd(t, fromText: true)
                    : Parsed<DateOnly>.Fail($"'{t}' is not a YYYYMMDD value date (for example 20210911).");
            case CellKind.Empty:
                return Parsed<DateOnly>.Fail("valuedate is empty.");
            default:
                return Parsed<DateOnly>.Fail($"'{cell.Original}' is not a date.");
        }
    }

    /// <summary>Costs "Date" (D8): a real Excel date; strict dd-MM-yyyy text is accepted and flagged.</summary>
    public static Parsed<DateOnly> CostsDate(RawCell cell) => cell.Kind switch
    {
        CellKind.DateTime => Parsed<DateOnly>.Success(DateOnly.FromDateTime(cell.DateTime), TimeWarning(cell.DateTime)),
        CellKind.Number when IsYyyyMmDd(cell.Number) =>
            Parsed<DateOnly>.Fail($"'{cell.Original}' is not an Excel date. Enter the date as a date (for example 28-11-2026)."),
        CellKind.Number => FromSerial(cell.Number) is { Ok: true } p
            ? Parsed<DateOnly>.Success(p.Value, "Number read as an Excel date serial. Format the cell as a date in Excel.")
            : FromSerial(cell.Number),
        CellKind.Text => FromStrictText(cell.Text, allowIso: false),
        CellKind.Empty => Parsed<DateOnly>.Fail("Date is empty."),
        _ => Parsed<DateOnly>.Fail($"'{cell.Original}' is not a date."),
    };

    private static bool IsYyyyMmDd(double n) => n >= 19000101 && n <= 21001231 && n == Math.Floor(n);

    private static Parsed<DateOnly> FromSerial(double serial)
    {
        if (serial != Math.Floor(serial))
            return Parsed<DateOnly>.Fail($"'{serial.ToString(CultureInfo.InvariantCulture)}' is not a whole Excel date number.");
        if (serial < MinSerial || serial > MaxSerial)
            return Parsed<DateOnly>.Fail($"'{serial.ToString(CultureInfo.InvariantCulture)}' is outside the accepted date range (1990–2100).");
        // Excel serial 1 = 1900-01-01 with the historic 1900 leap-year bug; for serials > 60 the
        // OLE Automation epoch (1899-12-30) gives the same dates as Excel.
        return Parsed<DateOnly>.Success(DateOnly.FromDateTime(DateTime.FromOADate(serial)));
    }

    private static Parsed<DateOnly> FromYyyyMmDd(string digits, bool fromText)
    {
        if (DateOnly.TryParseExact(digits, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) &&
            d.Year is >= 1990 and <= 2100)
            return Parsed<DateOnly>.Success(d, fromText ? "Value date stored as text." : null);
        return Parsed<DateOnly>.Fail($"'{digits}' is not a valid YYYYMMDD date.");
    }

    private static Parsed<DateOnly> FromStrictText(string text, bool allowIso)
    {
        var t = text.Trim();
        var m = DutchDate().Match(t);
        if (m.Success && DateOnly.TryParseExact(t, "dd-MM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            return InRange(d, $"Date '{t}' stored as text (read as dd-MM-yyyy).");
        if (allowIso && IsoDate().IsMatch(t) && DateOnly.TryParseExact(t, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
            return InRange(d, $"Date '{t}' stored as text (read as yyyy-MM-dd).");
        return Parsed<DateOnly>.Fail($"'{t}' is not a clear date. Use a real Excel date, or text in the form dd-MM-yyyy.");
    }

    private static Parsed<DateOnly> InRange(DateOnly d, string warning) =>
        d.Year is >= 1990 and <= 2100 ? Parsed<DateOnly>.Success(d, warning) : Parsed<DateOnly>.Fail($"{d:dd-MM-yyyy} is outside 1990–2100.");

    private static string? TimeWarning(DateTime dt) =>
        dt.TimeOfDay == TimeSpan.Zero ? null : "The date also has a time of day; only the date is used.";
}

/// <summary>Money interpretation. Always decimal, never double, after reading (see docs/FORMULAS.md).</summary>
public static partial class AmountParser
{
    /// <summary>Decimal places for EUR. Kept as a constant until per-currency precision is configured.</summary>
    public const int Precision = 2;

    [GeneratedRegex(@"^[+-]?\d+(?:[.,]\d{1,2})?$")] private static partial Regex Plain();
    [GeneratedRegex(@"^[+-]?\d{1,3}(?:\.\d{3})+(?:,\d{1,2})?$")] private static partial Regex DutchGrouped();
    [GeneratedRegex(@"^[+-]?\d{1,3}(?:,\d{3})+(?:\.\d{1,2})?$")] private static partial Regex EnglishGrouped();

    public static Parsed<decimal> Parse(RawCell cell, string columnHeader)
    {
        switch (cell.Kind)
        {
            case CellKind.Number:
                if (double.IsNaN(cell.Number) || double.IsInfinity(cell.Number) || Math.Abs(cell.Number) > 1e12)
                    return Parsed<decimal>.Fail($"{columnHeader}: '{cell.Original}' is not a usable amount.");
                // double -> decimal keeps 15 significant digits, which removes binary floating-point noise
                // such as 3004.2500000000005 while keeping every digit Excel displays.
                var value = (decimal)cell.Number;
                var rounded = Math.Round(value, Precision, MidpointRounding.AwayFromZero);
                return rounded == value
                    ? Parsed<decimal>.Success(value)
                    : Parsed<decimal>.Success(rounded, $"{columnHeader}: {value.ToString(CultureInfo.InvariantCulture)} has more than {Precision} decimals; rounded to {rounded.ToString(CultureInfo.InvariantCulture)}.");
            case CellKind.Text:
                return FromText(cell.Text, columnHeader);
            case CellKind.Empty:
                return Parsed<decimal>.Fail($"{columnHeader} is empty.");
            default:
                return Parsed<decimal>.Fail($"{columnHeader}: '{cell.Original}' is not an amount.");
        }
    }

    /// <summary>An amount typed in the app (same unambiguous rules as text cells, FORMULAS.md §A3).</summary>
    public static Parsed<decimal> ParseTyped(string? text, string label) =>
        string.IsNullOrWhiteSpace(text) ? Parsed<decimal>.Fail($"{label} is empty.")
            : FromText(text, label) is { Ok: true } p ? Parsed<decimal>.Success(p.Value) : FromText(text, label);

    [GeneratedRegex(@"^[+-]?\d{1,3}[.,]\d{3}$")] private static partial Regex AmbiguousThousands();

    private static Parsed<decimal> FromText(string text, string columnHeader)
    {
        var t = text.Trim().Replace("€", "").Replace("\u00A0", "").Replace(" ", "").Replace('\u2212', '-');

        // "1.234" or "1,234": thousands or decimals? Never guess.
        if (AmbiguousThousands().IsMatch(t))
            return Parsed<decimal>.Fail($"{columnHeader}: '{text.Trim()}' is not a clear amount (it could mean 1234 or 1.234). Enter it as a number in Excel.");

        string normalized;
        if (Plain().IsMatch(t)) normalized = t.Replace(',', '.');
        else if (DutchGrouped().IsMatch(t)) normalized = t.Replace(".", "").Replace(',', '.');
        else if (EnglishGrouped().IsMatch(t)) normalized = t.Replace(",", "");
        else return Parsed<decimal>.Fail($"{columnHeader}: '{text.Trim()}' is not an amount.");

        return decimal.TryParse(normalized, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)
            ? Parsed<decimal>.Success(v, $"{columnHeader}: amount '{text.Trim()}' stored as text.")
            : Parsed<decimal>.Fail($"{columnHeader}: '{text.Trim()}' is not an amount.");
    }
}

public static partial class CurrencyParser
{
    [GeneratedRegex(@"^[A-Z]{3}$")] private static partial Regex IsoCode();

    /// <summary>Three-letter ISO code (EUR, USD…). "€" and lower case are accepted and flagged.</summary>
    public static Parsed<string> Parse(RawCell cell)
    {
        if (cell.IsBlank) return Parsed<string>.Fail("Currency is empty.");
        if (cell.Kind != CellKind.Text) return Parsed<string>.Fail($"Currency '{cell.Original}' is not a currency code.");
        var t = cell.Text.Trim();
        if (t == "€") return Parsed<string>.Success("EUR", "Currency '€' read as EUR.");
        var upper = t.ToUpperInvariant();
        if (!IsoCode().IsMatch(upper)) return Parsed<string>.Fail($"Currency '{t}' is not a three-letter code such as EUR.");
        return Parsed<string>.Success(upper, upper == t ? null : $"Currency '{t}' read as {upper}.");
    }
}

public static partial class TextValue
{
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();

    /// <summary>Trim and collapse internal whitespace. Used for comparing; the original text is kept separately.</summary>
    public static string Normalize(string? text) => string.IsNullOrWhiteSpace(text) ? "" : Spaces().Replace(text.Trim(), " ");

    public static string Of(RawCell cell) => cell.Kind switch
    {
        CellKind.Empty => "",
        CellKind.Text => cell.Text,
        _ => cell.Original,
    };
}
