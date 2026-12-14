namespace PayLink.Modules.Payments.Domain.States;

/// <summary>
/// The biller has the request and PayLink waits for its answer: SentToBiller and Unknown.
/// In both, the biller's confirmation completes the payment and its refusal fails it (D-23: the first final answer wins).
/// </summary>
internal abstract class AwaitingBillerState : PaymentState
{
    public override TransitionResult Confirm(Payment payment, string? billerReference, DateTimeOffset now)
    {
        payment.MoveTo(PaymentStatus.Completed, now, null);
        payment.RecordBillerReference(billerReference);
        return TransitionResult.Applied;
    }

    public override TransitionResult Decline(Payment payment, string code, string reason, DateTimeOffset now)
    {
        payment.MoveTo(PaymentStatus.Failed, now, reason);
        payment.RecordFailure(code, reason);
        return TransitionResult.Applied;
    }
}
