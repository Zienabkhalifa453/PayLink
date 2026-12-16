using PayLink.Contracts.Catalog;

namespace PayLink.Modules.Fees;

/// <summary>
/// Fee and commission settings, bound from the "Fees" section of appsettings.json.
/// The numbers of §2.6 live in configuration, never in code.
/// </summary>
public sealed class FeesOptions
{
    public const string SectionName = "Fees";

    /// <summary>The fee rule for each biller category, e.g. Electricity: Fixed 2.50.</summary>
    public Dictionary<BillerCategory, FeeRuleOptions> Categories { get; set; } = [];

    /// <summary>Optional 0-fee promotion for one chosen biller (§2.6, D-04).</summary>
    public PromotionOptions? Promotion { get; set; }

    /// <summary>Agent share of the fee charged: 0.40 means 40% (§2.6).</summary>
    public decimal AgentCommissionRate { get; set; }
}

public enum FeeRuleType
{
    /// <summary>The same fee for every amount (electricity, water).</summary>
    Fixed,

    /// <summary>A share of the amount with a minimum fee (mobile top-up).</summary>
    Percentage,

    /// <summary>A fee per amount band (internet).</summary>
    Tiered,
}

public sealed class FeeRuleOptions
{
    public FeeRuleType Type { get; set; }

    /// <summary>Fixed: the fee.</summary>
    public decimal Amount { get; set; }

    /// <summary>Percentage: the share of the amount, 0.015 means 1.5%.</summary>
    public decimal Rate { get; set; }

    /// <summary>Percentage: the lowest fee charged.</summary>
    public decimal Minimum { get; set; }

    /// <summary>Tiered: bands in ascending order; the last band has no <see cref="FeeTierOptions.UpTo"/>.</summary>
    public List<FeeTierOptions> Tiers { get; set; } = [];
}

public sealed class FeeTierOptions
{
    /// <summary>Highest amount in the band, inclusive (D-04: 200.00 is in the "up to 200" band). Null = no limit.</summary>
    public decimal? UpTo { get; set; }

    public decimal Fee { get; set; }
}

public sealed class PromotionOptions
{
    /// <summary>The one biller whose fee is 0 during the promotion.</summary>
    public string BillerCode { get; set; } = string.Empty;

    /// <summary>First moment of the promotion, inclusive (Cairo time offset in the value, e.g. +02:00).</summary>
    public DateTimeOffset Start { get; set; }

    /// <summary>End of the promotion, exclusive.</summary>
    public DateTimeOffset End { get; set; }
}
