using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Fraud.Domain.Rules;

/// <summary>
/// FR-18, D-02: the bill amount (without the fee) must be inside the single-payment range.
/// A biller service's own range can only narrow the global one, never widen it.
/// </summary>
internal sealed class AmountRangeRule(AmountRangeOptions range) : FraudRule
{
    protected override Result Check(FraudCheckContext context)
    {
        var min = Math.Max(range.Min, context.ServiceMinAmount ?? range.Min);
        var max = Math.Min(range.Max, context.ServiceMaxAmount ?? range.Max);

        if (context.Amount < min)
        {
            return Result.Failure(new Error(
                "AMOUNT_BELOW_MIN",
                $"The amount must be at least {Display.Pounds(min)} EGP."));
        }

        if (context.Amount > max)
        {
            return Result.Failure(new Error(
                "AMOUNT_ABOVE_MAX",
                $"The amount must be at most {Display.Pounds(max)} EGP."));
        }

        return Result.Success();
    }
}
