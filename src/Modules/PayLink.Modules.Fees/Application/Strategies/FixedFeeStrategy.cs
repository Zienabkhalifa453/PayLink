namespace PayLink.Modules.Fees.Application.Strategies;

/// <summary>The same fee whatever the amount: electricity and water, 2.50 EGP.</summary>
internal sealed class FixedFeeStrategy(decimal fee) : IFeeStrategy
{
    public decimal Calculate(decimal amount) => fee;
}
