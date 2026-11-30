using FinanceCommandCenter.Core.Import;

namespace FinanceCommandCenter.Tests.Import;

public class ValueParserTests
{
    [Fact]
    public void Excel_serial_44440_is_1_September_2021() // SPEC §5 example
    {
        var p = DateParsers.TransactionDate(RawCell.FromNumber(44440));
        Assert.True(p.Ok);
        Assert.Equal(new DateOnly(2021, 9, 1), p.Value);
    }

    [Fact]
    public void Value_date_20210911_is_11_September_2021() // SPEC §5 example
    {
        var p = DateParsers.ValueDate(RawCell.FromNumber(20210911));
        Assert.True(p.Ok);
        Assert.Equal(new DateOnly(2021, 9, 11), p.Value);
    }

    [Fact]
    public void The_two_bank_date_columns_use_different_rules()
    {
        // A YYYYMMDD number in Transaction Date and a serial in valuedate are both rejected, not guessed.
        Assert.False(DateParsers.TransactionDate(RawCell.FromNumber(20210911)).Ok);
        Assert.Contains("YYYYMMDD", DateParsers.TransactionDate(RawCell.FromNumber(20210911)).Error);
        Assert.False(DateParsers.ValueDate(RawCell.FromNumber(44440)).Ok);
    }

    [Theory]
    [InlineData(20210231)] // 31 February
    [InlineData(20211301)] // month 13
    public void Impossible_value_dates_are_rejected(double value) =>
        Assert.False(DateParsers.ValueDate(RawCell.FromNumber(value)).Ok);

    [Fact]
    public void Real_excel_dates_are_accepted_everywhere()
    {
        var cell = RawCell.FromDate(new DateTime(2026, 11, 28));
        Assert.Equal(new DateOnly(2026, 11, 28), DateParsers.TransactionDate(cell).Value);
        Assert.Equal(new DateOnly(2026, 11, 28), DateParsers.ValueDate(cell).Value);
        Assert.Equal(new DateOnly(2026, 11, 28), DateParsers.CostsDate(cell).Value);
        Assert.Null(DateParsers.CostsDate(cell).Warning);
    }

    [Fact]
    public void Costs_text_date_in_strict_dd_MM_yyyy_is_accepted_and_flagged() // D8
    {
        var p = DateParsers.CostsDate(RawCell.FromText("28-11-2026"));
        Assert.True(p.Ok);
        Assert.Equal(new DateOnly(2026, 11, 28), p.Value);
        Assert.NotNull(p.Warning);
    }

    [Theory]
    [InlineData("28/11/2026")]
    [InlineData("11-28-2026")]
    [InlineData("1-2-2026")]
    [InlineData("2026-11-28")] // ISO is not part of D8 for Costs
    [InlineData("31-02-2026")]
    [InlineData("next Tuesday")]
    public void Ambiguous_or_invalid_costs_dates_are_rejected(string text) => // D8
        Assert.False(DateParsers.CostsDate(RawCell.FromText(text)).Ok);

    [Fact]
    public void Dates_outside_1990_to_2100_are_rejected()
    {
        Assert.False(DateParsers.TransactionDate(RawCell.FromNumber(100)).Ok);
        Assert.False(DateParsers.TransactionDate(RawCell.FromNumber(44440.5)).Ok);
    }

    [Theory]
    [InlineData(-100.0, "-100")]
    [InlineData(3104.25, "3104.25")]
    [InlineData(3004.2500000000005, "3004.25")] // floating-point noise from Excel formulas is removed
    [InlineData(0.1, "0.1")]
    public void Numbers_become_exact_decimals(double input, string expected)
    {
        var p = AmountParser.Parse(RawCell.FromNumber(input), "Cost");
        Assert.True(p.Ok);
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), p.Value);
        Assert.Null(p.Warning);
    }

    [Fact]
    public void More_than_two_decimals_is_rounded_with_a_warning()
    {
        var p = AmountParser.Parse(RawCell.FromNumber(12.345), "Cost");
        Assert.Equal(12.35m, p.Value); // half away from zero
        Assert.NotNull(p.Warning);
    }

    [Theory]
    [InlineData("-100,00", "-100.00")]
    [InlineData("-100.00", "-100.00")]
    [InlineData("1.234,56", "1234.56")]
    [InlineData("1,234.56", "1234.56")]
    [InlineData("€ 12,50", "12.50")]
    [InlineData("−5,00", "-5.00")] // Unicode minus
    public void Clear_text_amounts_are_accepted_and_flagged(string text, string expected)
    {
        var p = AmountParser.Parse(RawCell.FromText(text), "Cost");
        Assert.True(p.Ok, p.Error);
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), p.Value);
        Assert.NotNull(p.Warning);
    }

    [Theory]
    [InlineData("1.234")]
    [InlineData("1,234")]
    [InlineData("12.3.4")]
    [InlineData("ten")]
    [InlineData("")]
    public void Unclear_text_amounts_are_rejected(string text) =>
        Assert.False(AmountParser.Parse(RawCell.FromText(text), "Cost").Ok);

    [Theory]
    [InlineData("EUR", "EUR", false)]
    [InlineData(" usd ", "USD", true)]
    [InlineData("€", "EUR", true)]
    public void Currency_codes(string input, string expected, bool flagged)
    {
        var p = CurrencyParser.Parse(RawCell.FromText(input));
        Assert.True(p.Ok);
        Assert.Equal(expected, p.Value);
        Assert.Equal(flagged, p.Warning is not null);
    }

    [Theory]
    [InlineData("Euro")]
    [InlineData("E")]
    [InlineData("")]
    public void Invalid_currencies_are_rejected(string input) =>
        Assert.False(CurrencyParser.Parse(RawCell.FromText(input)).Ok);

    [Theory]
    [InlineData("Transaction Date", "transactiondate")]
    [InlineData("  transaction   date ", "transactiondate")]
    [InlineData("Value Date", "valuedate")]
    [InlineData("NAME 1", "name1")]
    public void Header_matching_ignores_only_spaces_and_capitals(string header, string expected) =>
        Assert.Equal(expected, Schemas.NormalizeHeader(header));
}
