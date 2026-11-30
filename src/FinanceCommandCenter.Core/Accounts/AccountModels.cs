using FinanceCommandCenter.Core.Import;

namespace FinanceCommandCenter.Core.Accounts;

/// <summary>SPEC §15 "account types".</summary>
public enum AccountType { Current, Savings, CreditCard, Cash, Investment, Other }

/// <summary>
/// A locally configured bank account (SPEC §15, §18). The bank sheet has no account or currency column,
/// so every imported bank row is assigned to one profile.
/// <see cref="Key"/> is the internal identifier stored with each bank row; it never changes, so the
/// account can be renamed freely. The first account (key "Main account", D44) exists from the start.
/// </summary>
public sealed record AccountProfile(long Id, string Key, string Name, string Currency, AccountType Type, string Group, bool IsDefault)
{
    /// <summary>The profile handed to the import engine: rows are stored under <see cref="Key"/>.</summary>
    public BankProfile ToBankProfile() => new(Key, Currency, Name);
}

/// <summary>What the user can edit on an account.</summary>
public sealed record AccountProfileInput(string Name, string Currency, AccountType Type, string Group);

/// <summary>An account change that is not allowed; the message is shown to the user as-is.</summary>
public sealed class AccountRuleException(string message) : Exception(message);

public static class AccountRules
{
    public const string DefaultKey = "Main account";
    public const int MaxNameLength = 60;

    public static AccountProfile DefaultProfile(long id = 1) =>
        new(id, DefaultKey, "Main account", "EUR", AccountType.Current, "", IsDefault: true);

    /// <summary>Cleans the input and checks it. Throws <see cref="AccountRuleException"/> with a plain message.</summary>
    public static AccountProfileInput Validate(AccountProfileInput input, IEnumerable<AccountProfile> others)
    {
        var name = TextValue.Normalize(input.Name);
        var group = TextValue.Normalize(input.Group);
        var currency = (input.Currency ?? "").Trim().ToUpperInvariant();
        if (name.Length == 0) throw new AccountRuleException("Give the account a name.");
        if (name.Length > MaxNameLength) throw new AccountRuleException($"The name is too long (at most {MaxNameLength} characters).");
        if (group.Length > MaxNameLength) throw new AccountRuleException($"The group name is too long (at most {MaxNameLength} characters).");
        if (currency.Length != 3 || !currency.All(c => c is >= 'A' and <= 'Z'))
            throw new AccountRuleException("The currency must be a three-letter code such as EUR.");
        if (!Enum.IsDefined(input.Type)) throw new AccountRuleException("Choose an account type.");
        if (others.Any(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new AccountRuleException($"There is already an account called '{name}'.");
        return new AccountProfileInput(name, currency, input.Type, group);
    }

    public static string TypeName(AccountType t) => t switch
    {
        AccountType.Current => "Current account",
        AccountType.Savings => "Savings account",
        AccountType.CreditCard => "Credit card",
        AccountType.Cash => "Cash",
        AccountType.Investment => "Investment account",
        _ => "Other",
    };
}
