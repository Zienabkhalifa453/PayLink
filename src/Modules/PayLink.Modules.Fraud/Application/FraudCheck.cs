using PayLink.Contracts.Fraud;
using PayLink.Modules.Fraud.Domain;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Fraud.Application;

/// <summary>The fraud chain behind <see cref="IFraudCheck"/>, for the Payments module.</summary>
internal sealed class FraudCheck(FraudPolicy policy, FraudOptions options) : IFraudCheck
{
    public FraudWindows WindowsAt(DateTimeOffset now)
    {
        // "Today" is the calendar day in Cairo (D-01), whatever the server's own time zone is.
        var zone = TimeZones.Find(options.DailyLimits.TimeZone);
        var localMidnight = TimeZoneInfo.ConvertTime(now, zone).Date;
        var startOfDay = new DateTimeOffset(localMidnight, zone.GetUtcOffset(localMidnight)).ToUniversalTime();

        return new FraudWindows(startOfDay, now.AddSeconds(-options.Velocity.WindowSeconds));
    }

    public Result Check(FraudCheckRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return policy.Evaluate(new FraudCheckContext
        {
            CustomerId = request.CustomerId,
            VerificationLevel = request.VerificationLevel,
            AccountBlocked = request.AccountBlocked,
            Amount = request.Amount,
            Fee = request.Fee,
            SpentToday = request.SpentToday,
            PaymentsInVelocityWindow = request.PaymentsInVelocityWindow,
            ServiceMinAmount = request.ServiceMinAmount,
            ServiceMaxAmount = request.ServiceMaxAmount,
            Now = request.Now,

            // Step 8 stores the 10-minute velocity block (D-14); until then only the window count applies.
            VelocityBlockedUntil = null,
        });
    }
}
