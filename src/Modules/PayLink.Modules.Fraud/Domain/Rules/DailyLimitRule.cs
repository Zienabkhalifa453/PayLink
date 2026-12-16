using PayLink.Contracts.Accounts;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Fraud.Domain.Rules;

/// <summary>
/// FR-18, D-01: today's payments plus this one, amount and fee, must stay within the daily limit
/// of the customer's verification level (5,000 basic, 30,000 verified).
/// </summary>
internal sealed class DailyLimitRule(DailyLimitOptions limits) : FraudRule
{
    protected override Result Check(FraudCheckContext context)
    {
        var limit = context.VerificationLevel == VerificationLevel.Verified ? limits.Verified : limits.Basic;
        if (context.SpentToday + context.Amount + context.Fee <= limit)
        {
            return Result.Success();
        }

        var left = Math.Max(0m, limit - context.SpentToday);
        return Result.Failure(new Error(
            "DAILY_LIMIT_EXCEEDED",
            $"This payment would pass your daily limit of {Display.Pounds(limit)} EGP. You can still pay {Display.PoundsAndPiasters(left)} EGP today, fee included."));
    }
}
