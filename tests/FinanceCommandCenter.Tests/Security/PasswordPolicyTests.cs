using FinanceCommandCenter.Core.Security;

namespace FinanceCommandCenter.Tests.Security;

public class PasswordPolicyTests
{
    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("elevenchars")]          // 11
    [InlineData("            ")]         // 12 spaces
    public void Rejects_weak_passwords(string password) =>
        Assert.False(PasswordPolicy.Check(password).IsAcceptable);

    [Theory]
    [InlineData("twelve chars")]         // exactly 12
    [InlineData("lamp river orange seven")]
    public void Accepts_twelve_or_more_characters(string password) =>
        Assert.True(PasswordPolicy.Check(password).IsAcceptable);

    [Fact]
    public void Counts_visible_characters_not_utf16_units()
    {
        // 11 visible characters, but the emoji is 2 UTF-16 code units.
        Assert.False(PasswordPolicy.Check("abcdefghij😀").IsAcceptable);
    }

    [Fact]
    public void Recommends_a_passphrase()
    {
        Assert.Contains("passphrase", PasswordPolicy.Check("Abcdefghijkl1!").Hint);
        Assert.StartsWith("Good", PasswordPolicy.Check("lamp river orange seven").Hint);
    }

    [Theory]
    [InlineData("I UNDERSTAND", true)]
    [InlineData("  I UNDERSTAND  ", true)]
    [InlineData("i understand", false)]
    [InlineData("I UNDERSTOOD", false)]
    [InlineData("", false)]
    public void Confirmation_phrase_must_match_exactly(string typed, bool expected) =>
        Assert.Equal(expected, PasswordPolicy.IsConfirmationPhraseCorrect(typed));
}
