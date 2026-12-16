using PayLink.Contracts.Catalog;

namespace PayLink.Contracts.Fees;

/// <summary>Public API of the Fees and Commissions module.</summary>
public interface IFeeCalculator
{
    /// <summary>PayLink's service fee for a bill (§2.6, including the promotion), rounded to 2 decimals.</summary>
    FeeQuote CalculateFee(string billerCode, BillerCategory category, decimal amount);

    /// <summary>The agent's share of a fee that was actually charged (§2.6, D-05: 0 during a 0-fee promotion).</summary>
    decimal CalculateCommission(decimal fee);
}

/// <summary>Bill amount, PayLink fee and the total the customer pays.</summary>
public sealed record FeeQuote(decimal Amount, decimal Fee)
{
    public decimal Total => Amount + Fee;
}
