namespace PayLink.Modules.Payments.Domain;

/// <summary>
/// A bill payment and its life cycle (§2.5). Only the transitions in the brief are possible (FR-11).
/// </summary>
public sealed class Payment
{
    // TDD red: not implemented yet; PaymentLifecycleTests describe the expected behaviour.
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
    public bool IsFinal => throw new NotImplementedException();

    public IReadOnlyList<PaymentStatusChange> History => throw new NotImplementedException();

    public static Payment Initiate(NewPayment details, DateTimeOffset now) => throw new NotImplementedException();

    /// <summary>Initiated → FundsHeld: fraud checks passed and the wallet hold succeeded.</summary>
    public void MarkFundsHeld(DateTimeOffset now) => throw new NotImplementedException();

    /// <summary>Initiated → Rejected: a fraud check failed or funds are insufficient.</summary>
    public void Reject(string code, string reason, DateTimeOffset now) => throw new NotImplementedException();

    /// <summary>FundsHeld → SentToBiller: the request is going to the biller.</summary>
    public void MarkSentToBiller(DateTimeOffset now) => throw new NotImplementedException();

    /// <summary>SentToBiller → Unknown: no answer within the timeout. The money stays held.</summary>
    public void MarkUnknown(DateTimeOffset now) => throw new NotImplementedException();

    /// <summary>The biller confirmed (reply, callback, re-query or settlement file).</summary>
    public TransitionResult Complete(string? billerReference, DateTimeOffset now) =>
        throw new NotImplementedException();

    /// <summary>The biller refused, or reconciliation proved it never received the payment.</summary>
    public TransitionResult Fail(string code, string reason, DateTimeOffset now) =>
        throw new NotImplementedException();

    /// <summary>Failed → Refunded: the hold was released to the wallet.</summary>
    public void MarkRefunded(DateTimeOffset now) => throw new NotImplementedException();
}
