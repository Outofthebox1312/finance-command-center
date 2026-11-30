namespace FinanceCommandCenter.Core.Security;

/// <summary>
/// Password rules from decision D3: password only, no recovery key, at least 12 characters,
/// passphrase recommended. The password is never used as the database key directly.
/// </summary>
public static class PasswordPolicy
{
    public const int MinimumLength = 12;

    /// <summary>The exact text the user must type to confirm they understand there is no recovery (D3/D21).</summary>
    public const string RequiredConfirmationPhrase = "I UNDERSTAND";

    public static PasswordCheck Check(string? password)
    {
        if (string.IsNullOrEmpty(password))
            return PasswordCheck.Fail("Enter a password.");

        // Count user-visible characters (so an emoji or accented letter counts as one).
        var length = new System.Globalization.StringInfo(password).LengthInTextElements;
        if (string.IsNullOrWhiteSpace(password))
            return PasswordCheck.Fail("The password cannot be only spaces.");
        if (length < MinimumLength)
            return PasswordCheck.Fail($"Use at least {MinimumLength} characters (you have {length}).");

        var words = password.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        var hint = words >= 4
            ? "Good: a passphrase of several words is easy to remember and hard to guess."
            : "Tip: a passphrase of 4 or more random words (for example 'lamp river orange seven') is stronger and easier to remember.";
        return new PasswordCheck(true, null, hint);
    }

    public static bool IsConfirmationPhraseCorrect(string? typed) =>
        string.Equals(typed?.Trim(), RequiredConfirmationPhrase, StringComparison.Ordinal);
}

public sealed record PasswordCheck(bool IsAcceptable, string? Problem, string? Hint)
{
    public static PasswordCheck Fail(string problem) => new(false, problem, null);
}
