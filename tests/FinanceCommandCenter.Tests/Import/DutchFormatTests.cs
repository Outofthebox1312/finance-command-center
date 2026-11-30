using FinanceCommandCenter.Core.Formatting;

namespace FinanceCommandCenter.Tests.Import;

public class DutchFormatTests
{
    [Theory]
    [InlineData("1234.56", "EUR", "€ 1.234,56")]
    [InlineData("-1234.5", "EUR", "€ -1.234,50")]
    [InlineData("0", "EUR", "€ 0,00")]
    [InlineData("1000000", "EUR", "€ 1.000.000,00")]
    [InlineData("12.5", "USD", "USD 12,50")]
    public void Money_uses_dutch_separators(string amount, string currency, string expected) => // D14
        Assert.Equal(expected, DutchFormat.Money(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), currency));

    [Fact]
    public void Dates_are_dd_MM_yyyy() => Assert.Equal("28-11-2026", DutchFormat.Date(new DateOnly(2026, 11, 28)));
}
