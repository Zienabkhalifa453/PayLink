using PayLink.Contracts.Fraud;
using PayLink.Modules.Fraud.Domain;
using PayLink.Modules.Fraud.Domain.Rules;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Fraud.Application;

/// <summary>
/// The fraud chain behind <see cref="IFraudCheck"/>, for the Payments module. It adds the one fact the caller
/// cannot know, the customer's VELOCITY block, and sets that block when the window overflows (D-14).
/// </summary>
internal sealed class FraudCheck(FraudPolicy policy, FraudOptions options, IVelocityBlocks blocks) : IFraudCheck
{
    public FraudWindows WindowsAt(DateTimeOffset now)
    {
        // "Today" is the calendar day in Cairo (D-01), whatever the server's own time zone is.
        var zone = TimeZones.Find(options.DailyLimits.TimeZone);
        var localMidnight = TimeZoneInfo.ConvertTime(now, zone).Date;
        var startOfDay = new DateTimeOffset(localMidnight, zone.GetUtcOffset(localMidnight)).ToUniversalTime();

        return new FraudWindows(startOfDay, now.AddSeconds(-options.Velocity.WindowSeconds));
    }

    public async Task<Result> CheckAsync(FraudCheckRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var blockedUntil = await blocks.ActiveUntilAsync(request.CustomerId, request.Now, cancellationToken);

        var result = policy.Evaluate(new FraudCheckContext
        {
            CustomerId = request.CustomerId,
            VerificationLevel = request.VerificationLevel,
            AccountBlocked = request.AccountBlocked,
            Amount = request.Amount,
            Fee = request.Fee,
            SpentToday = request.SpentToday,
            PaymentsInVelocityWindow = request.PaymentsInVelocityWindow,
            VelocityBlockedUntil = blockedUntil,
            ServiceMinAmount = request.ServiceMinAmount,
            ServiceMaxAmount = request.ServiceMaxAmount,
            Now = request.Now,
        });

        // US-6.02 AC2: the payment that overflows the window starts the block. A refusal during a block
        // does not start another one, so the block ends 10 minutes after the burst, not after the last try.
        if (result.IsFailure && result.Error.Code == VelocityRule.Code && blockedUntil is null)
        {
            await blocks.BlockAsync(
                request.CustomerId, request.Now.AddMinutes(options.Velocity.BlockMinutes), request.Now, cancellationToken);
        }

        return result;
    }
}
