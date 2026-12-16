using System.Globalization;
using System.Security.Cryptography;

namespace PayLink.Modules.Payments.Domain;

public enum ReversalStatus
{
    Requested,
    Approved,
    Rejected,
}

/// <summary>
/// US-9.03 (FR-27, D-11): a customer's request to get back the money of a Completed payment, decided by support.
/// It is separate from the payment, which stays Completed: the biller was paid and is not called again.
/// A payment has at most one Reversal (a unique index makes sure of it).
/// </summary>
public sealed class Reversal
{
    private Reversal()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>RV-yyyyMMdd-xxxxxxxxxx, copied to the ledger entries.</summary>
    public string Reference { get; private set; } = string.Empty;

    public Guid PaymentId { get; private set; }

    public string PaymentReference { get; private set; } = string.Empty;

    /// <summary>The customer whose bill it was, who asked for the Reversal and gets the money.</summary>
    public Guid CustomerId { get; private set; }

    /// <summary>What the customer gets back: amount + fee, or the amount alone (reversal.include_fee).</summary>
    public decimal Amount { get; private set; }

    public ReversalStatus Status { get; private set; }

    /// <summary>The customer's reason.</summary>
    public string Reason { get; private set; } = string.Empty;

    public DateTimeOffset RequestedAt { get; private set; }

    /// <summary>The support employee or admin who approved or rejected it.</summary>
    public Guid? DecidedBy { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>Why support rejected it (required to reject).</summary>
    public string? DecisionNote { get; private set; }

    public static Reversal Request(Payment payment, decimal amount, string reason, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(payment);
        return new Reversal
        {
            Id = Guid.NewGuid(),
            Reference = $"RV-{now.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{RandomNumberGenerator.GetHexString(10)}",
            PaymentId = payment.Id,
            PaymentReference = payment.Reference,
            CustomerId = payment.CustomerId,
            Amount = amount,
            Status = ReversalStatus.Requested,
            Reason = reason,
            RequestedAt = now,
        };
    }

    /// <summary>Only a Requested Reversal can be decided; false means it already was.</summary>
    public bool Approve(Guid decidedBy, DateTimeOffset now) => Decide(ReversalStatus.Approved, decidedBy, null, now);

    public bool Reject(Guid decidedBy, string note, DateTimeOffset now) => Decide(ReversalStatus.Rejected, decidedBy, note, now);

    private bool Decide(ReversalStatus status, Guid decidedBy, string? note, DateTimeOffset now)
    {
        if (Status != ReversalStatus.Requested)
        {
            return false;
        }

        Status = status;
        DecidedBy = decidedBy;
        DecidedAt = now;
        DecisionNote = note;
        return true;
    }
}
