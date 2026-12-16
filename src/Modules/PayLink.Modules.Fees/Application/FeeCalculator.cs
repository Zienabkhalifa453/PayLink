using PayLink.Contracts.Catalog;
using PayLink.Contracts.Fees;
using PayLink.Modules.Fees.Application.Strategies;
using PayLink.SharedKernel;

namespace PayLink.Modules.Fees.Application;

/// <summary>
/// Calculates PayLink's service fee and the agent commission from <see cref="FeesOptions"/>.
/// The fee rules themselves are strategies built by <see cref="FeeStrategyFactory"/>.
/// </summary>
public sealed class FeeCalculator : IFeeCalculator
{
    private readonly FeeStrategyFactory _strategies;
    private readonly decimal _commissionRate;

    public FeeCalculator(FeesOptions options, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(clock);
        _strategies = new FeeStrategyFactory(options, clock);
        _commissionRate = options.AgentCommissionRate;
    }

    public FeeQuote CalculateFee(string billerCode, BillerCategory category, decimal amount)
    {
        var fee = _strategies.Create(billerCode, category).Calculate(amount);
        return new FeeQuote(amount, Money.Round(fee));
    }

    /// <summary>The agent's share of the fee actually charged, so a 0-fee promotion pays no commission (D-05).</summary>
    public decimal CalculateCommission(decimal fee) => Money.Round(fee * _commissionRate);
}
