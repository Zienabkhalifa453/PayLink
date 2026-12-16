using PayLink.Contracts.Catalog;

namespace PayLink.Modules.Fees.Application.Strategies;

/// <summary>
/// Factory pattern: reads <see cref="FeesOptions"/> and builds the right strategy for a biller,
/// wrapped in the promotion decorator when that biller is the promoted one.
/// It is the only place that knows which class goes with which <see cref="FeeRuleType"/>.
/// </summary>
internal sealed class FeeStrategyFactory(FeesOptions options, TimeProvider clock)
{
    public IFeeStrategy Create(string billerCode, BillerCategory category)
    {
        if (!options.Categories.TryGetValue(category, out var rule))
        {
            throw new InvalidOperationException(
                $"No fee rule is configured for the {category} category (Fees:Categories:{category}).");
        }

        IFeeStrategy strategy = rule.Type switch
        {
            FeeRuleType.Fixed => new FixedFeeStrategy(rule.Amount),
            FeeRuleType.Percentage => new PercentageFeeStrategy(rule.Rate, rule.Minimum),
            FeeRuleType.Tiered => new TieredFeeStrategy(ValidTiers(category, rule.Tiers)),
            _ => throw new InvalidOperationException($"Unknown fee rule type {rule.Type} for the {category} category."),
        };

        var promotion = options.Promotion;
        return promotion is not null && string.Equals(promotion.BillerCode, billerCode, StringComparison.OrdinalIgnoreCase)
            ? new PromotionFeeDecorator(strategy, promotion, clock)
            : strategy;
    }

    private static List<FeeTierOptions> ValidTiers(BillerCategory category, List<FeeTierOptions> tiers)
    {
        if (tiers.Count == 0 || tiers[^1].UpTo is not null)
        {
            throw new InvalidOperationException(
                $"The last fee band of the {category} category must have no UpTo, so every amount has a fee (Fees:Categories:{category}:Tiers).");
        }

        return tiers;
    }
}
