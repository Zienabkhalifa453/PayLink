using PayLink.SharedKernel;

namespace PayLink.Modules.Fees.Application.Strategies;

/// <summary>A share of the amount with a minimum fee: mobile top-up, 1.5% and at least 1 EGP.</summary>
internal sealed class PercentageFeeStrategy(decimal rate, decimal minimum) : IFeeStrategy
{
    // Round first, then apply the minimum: 66.67 x 1.5% = 1.00005 -> 1.00 (D-04).
    public decimal Calculate(decimal amount) => Math.Max(Money.Round(amount * rate), minimum);
}
