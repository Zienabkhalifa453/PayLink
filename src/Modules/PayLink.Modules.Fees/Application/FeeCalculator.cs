using PayLink.Contracts.Catalog;
using PayLink.Contracts.Fees;
using PayLink.SharedKernel;

namespace PayLink.Modules.Fees.Application;

/// <summary>Calculates PayLink's service fee and the agent commission from <see cref="FeesOptions"/>.</summary>
public sealed class FeeCalculator : IFeeCalculator
{
    private readonly FeesOptions _options;
    private readonly TimeProvider _clock;

    public FeeCalculator(FeesOptions options, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(clock);
        _options = options;
        _clock = clock;
    }

    public FeeQuote CalculateFee(string billerCode, BillerCategory category, decimal amount)
    {
        if (!_options.Categories.TryGetValue(category, out var rule))
        {
            throw new InvalidOperationException(
                $"No fee rule is configured for the {category} category (Fees:Categories:{category}).");
        }

        // The promotion is checked on every call against the clock, so it starts and ends without a restart.
        var promotion = _options.Promotion;
        var now = _clock.GetUtcNow();
        if (promotion is not null
            && string.Equals(promotion.BillerCode, billerCode, StringComparison.OrdinalIgnoreCase)
            && now >= promotion.Start
            && now < promotion.End)
        {
            return new FeeQuote(amount, 0m);
        }

        decimal fee;
        switch (rule.Type)
        {
            case FeeRuleType.Fixed:
                fee = rule.Amount;
                break;

            case FeeRuleType.Percentage:
                // Round first, then apply the minimum: 66.67 x 1.5% = 1.00005 -> 1.00 (D-04).
                fee = Math.Max(Money.Round(amount * rule.Rate), rule.Minimum);
                break;

            case FeeRuleType.Tiered:
                // "Up to" is inclusive: 200.00 is in the "up to 200" band (D-04).
                var tier = rule.Tiers.Find(t => t.UpTo is null || amount <= t.UpTo)
                    ?? throw new InvalidOperationException(
                        $"No fee band of the {category} category covers {amount} EGP (Fees:Categories:{category}:Tiers).");
                fee = tier.Fee;
                break;

            default:
                throw new InvalidOperationException($"Unknown fee rule type {rule.Type} for the {category} category.");
        }

        return new FeeQuote(amount, Money.Round(fee));
    }

    /// <summary>The agent's share of the fee actually charged, so a 0-fee promotion pays no commission (D-05).</summary>
    public decimal CalculateCommission(decimal fee) => Money.Round(fee * _options.AgentCommissionRate);
}
