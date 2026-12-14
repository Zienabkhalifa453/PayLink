using PayLink.Contracts.Catalog;
using PayLink.Contracts.Fees;

namespace PayLink.Modules.Fees.Application;

/// <summary>Calculates PayLink's service fee and the agent commission from <see cref="FeesOptions"/>.</summary>
public sealed class FeeCalculator : IFeeCalculator
{
    // TDD red: not implemented yet; FeeCalculatorTests describe the expected behaviour.
    public FeeCalculator(FeesOptions options, TimeProvider clock)
    {
    }

    public FeeQuote CalculateFee(string billerCode, BillerCategory category, decimal amount) =>
        throw new NotImplementedException();

    public decimal CalculateCommission(decimal fee) =>
        throw new NotImplementedException();
}
