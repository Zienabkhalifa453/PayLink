using System.Globalization;
using System.Security.Cryptography;

namespace PayLink.Modules.Payments.Domain;

/// <summary>
/// A bill payment and its life cycle (§2.5). Only the transitions in the brief are possible (FR-11).
/// </summary>
public sealed class Payment
{
    /// <summary>Every transition §2.5 allows. Anything not in this table is refused.</summary>
    private static readonly HashSet<(PaymentStatus From, PaymentStatus To)> _allowedTransitions =
    [
        (PaymentStatus.Initiated, PaymentStatus.FundsHeld),
        (PaymentStatus.Initiated, PaymentStatus.Rejected),
        (PaymentStatus.FundsHeld, PaymentStatus.SentToBiller),
        (PaymentStatus.SentToBiller, PaymentStatus.Completed),
        (PaymentStatus.SentToBiller, PaymentStatus.Failed),
        (PaymentStatus.SentToBiller, PaymentStatus.Unknown),
        (PaymentStatus.Unknown, PaymentStatus.Completed),
        (PaymentStatus.Unknown, PaymentStatus.Failed),
        (PaymentStatus.Failed, PaymentStatus.Refunded),
    ];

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
    public bool IsFinal =>
        Status is PaymentStatus.Completed or PaymentStatus.Rejected or PaymentStatus.Refunded;

    public IReadOnlyList<PaymentStatusChange> History => _history;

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
    public void MarkFundsHeld(DateTimeOffset now) => MoveTo(PaymentStatus.FundsHeld, "hold funds", now, null);

    /// <summary>Initiated → Rejected: a fraud check failed or funds are insufficient.</summary>
    public void Reject(string code, string reason, DateTimeOffset now)
    {
        MoveTo(PaymentStatus.Rejected, "be rejected", now, reason);
        FailureCode = code;
        FailureReason = reason;
    }

    /// <summary>FundsHeld → SentToBiller: the request is going to the biller.</summary>
    public void MarkSentToBiller(DateTimeOffset now) =>
        MoveTo(PaymentStatus.SentToBiller, "be sent to the biller", now, null);

    /// <summary>SentToBiller → Unknown: no answer within the timeout. The money stays held.</summary>
    public void MarkUnknown(DateTimeOffset now) =>
        MoveTo(PaymentStatus.Unknown, "time out", now, "No answer from the biller in time.");

    /// <summary>The biller confirmed (reply, callback, re-query or settlement file).</summary>
    public TransitionResult Complete(string? billerReference, DateTimeOffset now)
    {
        if (Status == PaymentStatus.Completed)
        {
            return TransitionResult.IgnoredDuplicate;
        }

        if (!_allowedTransitions.Contains((Status, PaymentStatus.Completed)))
        {
            return TransitionResult.Conflict;
        }

        MoveTo(PaymentStatus.Completed, "complete", now, null);
        BillerReference = billerReference;
        return TransitionResult.Applied;
    }

    /// <summary>The biller refused, or reconciliation proved it never received the payment.</summary>
    public TransitionResult Fail(string code, string reason, DateTimeOffset now)
    {
        if (Status is PaymentStatus.Failed or PaymentStatus.Refunded)
        {
            return TransitionResult.IgnoredDuplicate;
        }

        if (!_allowedTransitions.Contains((Status, PaymentStatus.Failed)))
        {
            return TransitionResult.Conflict;
        }

        MoveTo(PaymentStatus.Failed, "fail", now, reason);
        FailureCode = code;
        FailureReason = reason;
        return TransitionResult.Applied;
    }

    /// <summary>Failed → Refunded: the hold was released to the wallet.</summary>
    public void MarkRefunded(DateTimeOffset now) => MoveTo(PaymentStatus.Refunded, "be refunded", now, null);

    private void MoveTo(PaymentStatus to, string step, DateTimeOffset now, string? reason)
    {
        if (!_allowedTransitions.Contains((Status, to)))
        {
            throw new InvalidPaymentTransitionException(Status, step);
        }

        _history.Add(new PaymentStatusChange(Status, to, now, reason));
        Status = to;
        UpdatedAt = now;
    }

    /// <summary>PL-yyyyMMdd- plus 10 random hex digits (40 bits), e.g. PL-20261214-3F9A2C1B7D.</summary>
    private static string NewReference(DateTimeOffset now) =>
        $"PL-{now.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{RandomNumberGenerator.GetHexString(10)}";
}
