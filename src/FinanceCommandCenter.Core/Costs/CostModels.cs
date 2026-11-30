using FinanceCommandCenter.Core.Formatting;
using FinanceCommandCenter.Core.Import;

namespace FinanceCommandCenter.Core.Costs;

/// <summary>
/// One part of a split purchase (SPEC §9 "transaction splits"). The parts of a purchase always add up exactly
/// to its Cost (FORMULAS.md §G2). The imported row itself is never changed; the split is kept alongside it.
/// </summary>
public sealed record CostSplit(int PartNo, decimal Amount, string Category, string Categories2, string Note);

/// <summary>Merchant normalisation: a description that contains <see cref="Pattern"/> belongs to <see cref="Merchant"/>.</summary>
public sealed record MerchantRule(long Id, string Pattern, string Merchant);

/// <summary>A category (main + subcategory) with how many purchases use it.</summary>
public sealed record CategoryInfo(string Category, string Categories2, int Purchases, bool CreatedInApp);

/// <summary>A Costs edit that is not allowed; the message is shown to the user as-is.</summary>
public sealed class CostRuleException(string message) : Exception(message);

public static class CostRules
{
    public const int MaxTextLength = 80;

    /// <summary>Trim, collapse spaces, check length. Tags are compared ignoring capitals.</summary>
    public static string CleanTag(string? tag)
    {
        var t = TextValue.Normalize(tag);
        if (t.Length == 0) throw new CostRuleException("Type a tag first.");
        if (t.Length > 40) throw new CostRuleException("A tag can be at most 40 characters.");
        return t;
    }

    public static (string Category, string Categories2) CleanCategory(string? category, string? categories2)
    {
        var c = TextValue.Normalize(category);
        var c2 = TextValue.Normalize(categories2);
        if (c.Length == 0) throw new CostRuleException("Choose or type a category.");
        if (c.Length > MaxTextLength || c2.Length > MaxTextLength) throw new CostRuleException($"A category can be at most {MaxTextLength} characters.");
        return (c, c2);
    }

    /// <summary>FORMULAS.md §G2: at least two parts, none zero, at most 2 decimals, adding up exactly to the purchase.</summary>
    public static IReadOnlyList<CostSplit> ValidateSplit(decimal cost, string currency, IReadOnlyList<CostSplit> parts)
    {
        if (parts.Count == 0) return [];
        if (parts.Count < 2) throw new CostRuleException("A split needs at least two parts.");
        var clean = new List<CostSplit>();
        for (var i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            if (p.Amount == 0m) throw new CostRuleException($"Part {i + 1} has no amount.");
            if (decimal.Round(p.Amount, AmountParser.Precision) != p.Amount) throw new CostRuleException($"Part {i + 1} has more than {AmountParser.Precision} decimals.");
            var (c, c2) = CleanCategory(p.Category, p.Categories2);
            var note = TextValue.Normalize(p.Note);
            if (note.Length > MaxTextLength) throw new CostRuleException($"The note of part {i + 1} is too long.");
            clean.Add(new CostSplit(i + 1, p.Amount, c, c2, note));
        }
        var sum = clean.Sum(p => p.Amount);
        if (sum != cost)
            throw new CostRuleException($"The parts add up to {DutchFormat.Money(sum, currency)}, but the purchase is {DutchFormat.Money(cost, currency)} " +
                                        $"(difference {DutchFormat.Money(cost - sum, currency)}).");
        return clean;
    }

    public static (string Pattern, string Merchant) CleanMerchantRule(string? pattern, string? merchant)
    {
        var p = TextValue.Normalize(pattern);
        var m = TextValue.Normalize(merchant);
        if (p.Length < 2) throw new CostRuleException("Type at least two characters that appear in the description.");
        if (m.Length == 0) throw new CostRuleException("Type the merchant name.");
        if (p.Length > MaxTextLength || m.Length > MaxTextLength) throw new CostRuleException($"At most {MaxTextLength} characters.");
        return (p, m);
    }

    /// <summary>
    /// FORMULAS.md §G3: the merchant of a description is the rule with the longest pattern found in it (ignoring
    /// capitals and extra spaces); without a matching rule it is the description itself (spaces tidied).
    /// </summary>
    public static string MerchantFor(string description, IReadOnlyList<MerchantRule> rules)
    {
        var d = TextValue.Normalize(description);
        return rules.Where(r => d.Contains(r.Pattern, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => r.Pattern.Length).ThenBy(r => r.Id)
            .Select(r => r.Merchant).FirstOrDefault() ?? d;
    }
}
