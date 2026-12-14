using System.Globalization;
using System.Security.Cryptography;
using PayLink.Modules.Payments.Domain.States;

namespace PayLink.Modules.Payments.Domain;

/// <summary>
/// A bill payment and its life cycle (§2.5). Only the transitions in the brief are possible (FR-11).
/// Each step is handed to the current <see cref="PaymentState"/>, which decides whether it is allowed.
/// </summary>
public sealed class Payment
{
    private readonly List<PaymentStatusChange> _history = [];

    private Payment()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Unique PayLink reference sent to the biller, e.g. PL-20261214-3F9A2C1B7D.</summary>
    public string Reference { get; private set; } = string.Empty;

    public Guid CustomerId { get; private set; }

    public Guid? AgentId { get; private set; }

    public Guid BillerServiceId { get; private set; }

    public string BillerCode { get; private set; } = string.Empty;

    public string AccountNumber { get; private set; } = string.Empty;

    public decimal Amount { get; private set; }

    public decimal Fee { get; private set; }

    public decimal Total { get; private set; }

    public PaymentStatus Status { get; private set; }

    public string? FailureCode { get; private set; }

    public string? FailureReason { get; private set; }

    /// <summary>The biller's own reference, once it confirms.</summary>
    public string? BillerReference { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Completed, Rejected and Refunded are final (§2.5).</summary>
    public bool IsFinal => State.IsFinal;

    public IReadOnlyList<PaymentStatusChange> History => _history;

    /// <summary>The state object for <see cref="Status"/>. Only the status is stored, so loading from the database needs nothing more.</summary>
    private PaymentState State => PaymentState.Of(Status);

    public static Payment Initiate(NewPayment details, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);

        var payment = new Payment
        {
            Id = Guid.NewGuid(),
            Reference = NewReference(now),
            CustomerId = details.CustomerId,
            AgentId = details.AgentId,
            BillerServiceId = details.BillerServiceId,
            BillerCode = details.BillerCode,
            AccountNumber = details.AccountNumber,
            Amount = details.Amount,
            Fee = details.Fee,
            Total = details.Amount + details.Fee,
            Status = PaymentStatus.Initiated,
            CreatedAt = now,
            UpdatedAt = now,
        };
        payment._history.Add(new PaymentStatusChange(null, PaymentStatus.Initiated, now, null));
        return payment;
    }

    /// <summary>Initiated → FundsHeld: fraud checks passed and the wallet hold succeeded.</summary>
    public void MarkFundsHeld(DateTimeOffset now) => State.HoldFunds(this, now);

    /// <summary>Initiated → Rejected: a fraud check failed or funds are insufficient.</summary>
    public void Reject(string code, string reason, DateTimeOffset now) => State.Reject(this, code, reason, now);

    /// <summary>FundsHeld → SentToBiller: the request is going to the biller.</summary>
    public void MarkSentToBiller(DateTimeOffset now) => State.SendToBiller(this, now);

    /// <summary>SentToBiller → Unknown: no answer within the timeout. The money stays held.</summary>
    public void MarkUnknown(DateTimeOffset now) => State.TimeOut(this, now);

    /// <summary>The biller confirmed (reply, callback, re-query or settlement file).</summary>
    public TransitionResult Complete(string? billerReference, DateTimeOffset now) =>
        State.Confirm(this, billerReference, now);

    /// <summary>The biller refused, or reconciliation proved it never received the payment.</summary>
    public TransitionResult Fail(string code, string reason, DateTimeOffset now) =>
        State.Decline(this, code, reason, now);

    /// <summary>Failed → Refunded: the hold was released to the wallet.</summary>
    public void MarkRefunded(DateTimeOffset now) => State.Refund(this, now);

    /// <summary>Called by the states only: records the change in the history and moves to <paramref name="to"/>.</summary>
    internal void MoveTo(PaymentStatus to, DateTimeOffset now, string? reason)
    {
        _history.Add(new PaymentStatusChange(Status, to, now, reason));
        Status = to;
        UpdatedAt = now;
    }

    internal void RecordFailure(string code, string reason)
    {
        FailureCode = code;
        FailureReason = reason;
    }

    internal void RecordBillerReference(string? billerReference) => BillerReference = billerReference;

    /// <summary>PL-yyyyMMdd- plus 10 random hex digits (40 bits), e.g. PL-20261214-3F9A2C1B7D.</summary>
    private static string NewReference(DateTimeOffset now) =>
        $"PL-{now.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{RandomNumberGenerator.GetHexString(10)}";
}
