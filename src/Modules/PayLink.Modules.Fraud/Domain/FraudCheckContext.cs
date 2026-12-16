using PayLink.Contracts.Accounts;

namespace PayLink.Modules.Fraud.Domain;

/// <summary>
/// Everything the fraud rules need to judge one new payment. The caller gathers the facts
/// (account status from Accounts, today's spending from Payments, recent payment count from
/// the velocity record), so the rules themselves stay pure and easy to test.
/// </summary>
public sealed record FraudCheckContext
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

    /// <summary>End of an active velocity block, if any. The block ends exactly at this time.</summary>
    public DateTimeOffset? VelocityBlockedUntil { get; init; }

    /// <summary>The biller service's own range; it can only narrow the global range (D-02).</summary>
    public decimal? ServiceMinAmount { get; init; }

    public decimal? ServiceMaxAmount { get; init; }

    public required DateTimeOffset Now { get; init; }
}
