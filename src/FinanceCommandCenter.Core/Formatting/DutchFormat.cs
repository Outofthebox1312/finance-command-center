using System.Globalization;

namespace FinanceCommandCenter.Core.Formatting;

/// <summary>
/// D14: Dutch formatting (€ 1.234,56 and 28-11-2026) with English UI text. Built from fixed settings,
/// not the PC's regional settings, so it looks the same everywhere (including the browser demo).
/// </summary>
public static class DutchFormat
{
    private static readonly NumberFormatInfo Numbers = new()
    {
        NumberDecimalSeparator = ",",
        NumberGroupSeparator = ".",
        NumberGroupSizes = [3],
        NegativeSign = "-",
    };

    /// <summary>€ 1.234,56 / € -1.234,56. Other currencies show their code: USD 12,50.</summary>
    public static string Money(decimal amount, string currency = "EUR")
    {
        var number = amount.ToString("#,##0.00", Numbers);
        return (currency == "EUR" ? "€ " : currency + " ") + number;
    }

    public static string Date(DateOnly date) => date.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);

    public static string FileSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} bytes",
        < 1024 * 1024 => (bytes / 1024m).ToString("0", Numbers) + " KB",
        _ => (bytes / (1024m * 1024m)).ToString("#,##0.0", Numbers) + " MB",
    };
}
