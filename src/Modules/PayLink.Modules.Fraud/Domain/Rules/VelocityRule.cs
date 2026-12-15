using System.Globalization;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Fraud.Domain.Rules;

/// <summary>
/// FR-19, D-14: an active velocity block, then the number of payments in the window.
/// With MaxPayments = 5 the 6th payment in 60 seconds is refused; FraudCheck then sets the 10-minute block.
/// </summary>
internal sealed class VelocityRule(VelocityOptions velocity) : FraudRule
{
    public const string Code = "VELOCITY_BLOCKED";

    protected override Result Check(FraudCheckContext context)
    {
        // The block ends exactly at its end time.
        if (context.VelocityBlockedUntil is { } blockedUntil && context.Now < blockedUntil)
        {
            return Result.Failure(new Error(
                Code,
                $"Payments are paused until {blockedUntil.ToString("HH:mm", CultureInfo.InvariantCulture)} because of too many payments in a short time."));
        }

        if (context.PaymentsInVelocityWindow >= velocity.MaxPayments)
        {
            return Result.Failure(new Error(
                Code,
                $"Too many payments: at most {velocity.MaxPayments} in {velocity.WindowSeconds} seconds. Payments are paused for {velocity.BlockMinutes} minutes."));
        }

        return Result.Success();
    }
}
