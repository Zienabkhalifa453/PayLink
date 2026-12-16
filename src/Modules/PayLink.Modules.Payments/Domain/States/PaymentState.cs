namespace PayLink.Modules.Payments.Domain.States;

/// <summary>
/// State pattern: what a payment may do depends on its state (§2.5). Each state class allows
/// only its own rows of the life cycle; everything else falls through to the defaults below.
/// PayLink's own steps throw (a bug), biller outcomes return <see cref="TransitionResult.Conflict"/>
/// (they come from outside and must never crash the caller).
/// States hold no data, so one shared instance per state is enough.
/// </summary>
internal abstract class PaymentState
{
    public abstract PaymentStatus Status { get; }

    /// <summary>Completed, Rejected and Refunded are final (§2.5).</summary>
    public virtual bool IsFinal => false;

    public static PaymentState Of(PaymentStatus status) => status switch
    {
        PaymentStatus.Initiated => InitiatedState.Instance,
        PaymentStatus.FundsHeld => FundsHeldState.Instance,
        PaymentStatus.SentToBiller => SentToBillerState.Instance,
        PaymentStatus.Unknown => UnknownState.Instance,
        PaymentStatus.Completed => CompletedState.Instance,
        PaymentStatus.Failed => FailedState.Instance,
        PaymentStatus.Rejected => RejectedState.Instance,
        PaymentStatus.Refunded => RefundedState.Instance,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown payment status."),
    };

    public virtual void HoldFunds(Payment payment, DateTimeOffset now) => throw Refuse("hold funds");

    public virtual void Reject(Payment payment, string code, string reason, DateTimeOffset now) =>
        throw Refuse("be rejected");

    public virtual void SendToBiller(Payment payment, DateTimeOffset now) => throw Refuse("be sent to the biller");

    public virtual void TimeOut(Payment payment, DateTimeOffset now) => throw Refuse("time out");

    public virtual void Refund(Payment payment, DateTimeOffset now) => throw Refuse("be refunded");

    public virtual TransitionResult Confirm(Payment payment, string? billerReference, DateTimeOffset now) =>
        TransitionResult.Conflict;

    public virtual TransitionResult Decline(Payment payment, string code, string reason, DateTimeOffset now) =>
        TransitionResult.Conflict;

    private InvalidPaymentTransitionException Refuse(string step) => new(Status, step);
}
