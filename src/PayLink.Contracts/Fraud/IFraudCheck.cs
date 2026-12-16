using PayLink.Contracts.Accounts;
using PayLink.SharedKernel.Results;

namespace PayLink.Contracts.Fraud;

/// <summary>
/// The fraud and limit checks of FR-18, FR-19 and FR-21, as one chain (D-37). Implemented by the Fraud Checks
/// module. The caller gathers the facts (it owns the payments); the rules decide.
/// </summary>
public interface IFraudCheck
{
    /// <summary>Where "today" (Africa/Cairo calendar day, D-01) and the velocity window (D-14) start.</summary>
    FraudWindows WindowsAt(DateTimeOffset now);

    /// <summary>
    /// Manual block, then velocity (including an active VELOCITY block), then single-payment range, then daily limit.
    /// The first failure wins. The payment that overflows the velocity window also starts a VELOCITY block (D-14).
    /// </summary>
    Task<Result> CheckAsync(FraudCheckRequest request, CancellationToken cancellationToken = default);
}

public sealed record FraudWindows(DateTimeOffset StartOfDay, DateTimeOffset VelocityWindowStart);

/// <summary>The facts about one new payment, gathered by the caller.</summary>
public sealed record FraudCheckRequest
{
    public required Guid CustomerId { get; init; }

    public required VerificationLevel VerificationLevel { get; init; }

    /// <summary>Blocked by a support employee (FR-21).</summary>
    public bool AccountBlocked { get; init; }

    /// <summary>Bill amount without the fee.</summary>
    public required decimal Amount { get; init; }

    public required decimal Fee { get; init; }

    /// <summary>Amount + fee of today's payments that count toward the limit (D-01), before this one.</summary>
    public decimal SpentToday { get; init; }

    /// <summary>Payments the customer created in the velocity window, before this one (D-14).</summary>
    public int PaymentsInVelocityWindow { get; init; }

    /// <summary>The service's own range, captured when the Quote was made (US-2.02 AC3).</summary>
    public decimal? ServiceMinAmount { get; init; }

    public decimal? ServiceMaxAmount { get; init; }

    public required DateTimeOffset Now { get; init; }
}
