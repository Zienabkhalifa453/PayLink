using System.Globalization;
using PayLink.Contracts.Accounts;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Fraud.Domain;

/// <summary>
/// Decides whether a new payment may go ahead (FR-18, FR-19, FR-21).
/// Checks run in the order of D-37 and the first failure wins:
/// manual block → velocity → single-payment range → daily limit.
/// </summary>
public sealed class FraudPolicy
{
    private readonly FraudOptions _options;

    public FraudPolicy(FraudOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    public Result Evaluate(FraudCheckContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // 1. Manual block by support (FR-21).
        if (context.AccountBlocked)
        {
            return Result.Failure(new Error(
                "ACCOUNT_BLOCKED",
                "Your account is blocked. Please contact customer support."));
        }

        // 2. Velocity (FR-19, D-14): an active block, then the count in the window.
        var velocity = _options.Velocity;
        if (context.VelocityBlockedUntil is { } blockedUntil && context.Now < blockedUntil)
        {
            return Result.Failure(new Error(
                "VELOCITY_BLOCKED",
                $"Payments are paused until {blockedUntil.ToString("HH:mm", CultureInfo.InvariantCulture)} because of too many payments in a short time."));
        }

        if (context.PaymentsInVelocityWindow >= velocity.MaxPayments)
        {
            return Result.Failure(new Error(
                "VELOCITY_LIMIT_REACHED",
                $"Too many payments: at most {velocity.MaxPayments} in {velocity.WindowSeconds} seconds. Payments are paused for {velocity.BlockMinutes} minutes."));
        }

        // 3. Single-payment range on the bill amount (FR-18, D-02). A service range can only narrow the global one.
        var range = _options.PaymentAmount;
        var min = Math.Max(range.Min, context.ServiceMinAmount ?? range.Min);
        var max = Math.Min(range.Max, context.ServiceMaxAmount ?? range.Max);
        if (context.Amount < min)
        {
            return Result.Failure(new Error(
                "AMOUNT_BELOW_MINIMUM",
                $"The amount must be at least {Pounds(min)} EGP."));
        }

        if (context.Amount > max)
        {
            return Result.Failure(new Error(
                "AMOUNT_ABOVE_MAXIMUM",
                $"The amount must be at most {Pounds(max)} EGP."));
        }

        // 4. Daily limit on amount + fee, by verification level (FR-18, D-01).
        var limit = context.VerificationLevel == VerificationLevel.Verified
            ? _options.DailyLimits.Verified
            : _options.DailyLimits.Basic;
        if (context.SpentToday + context.Amount + context.Fee > limit)
        {
            var left = Math.Max(0m, limit - context.SpentToday);
            return Result.Failure(new Error(
                "DAILY_LIMIT_EXCEEDED",
                $"This payment would pass your daily limit of {Pounds(limit)} EGP. You can still pay {left.ToString("#,0.00", CultureInfo.InvariantCulture)} EGP today, fee included."));
        }

        return Result.Success();
    }

    /// <summary>5000 → "5,000", 5000.5 → "5,000.5".</summary>
    private static string Pounds(decimal amount) => amount.ToString("#,0.##", CultureInfo.InvariantCulture);
}
