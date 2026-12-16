namespace PayLink.Modules.Payments.Domain.States;

/// <summary>Request sent. Next: Completed, Failed, or Unknown when the biller does not answer in time.</summary>
internal sealed class SentToBillerState : AwaitingBillerState
{
    public static readonly SentToBillerState Instance = new();

    private SentToBillerState()
    {
    }

    public override PaymentStatus Status => PaymentStatus.SentToBiller;

    public override void TimeOut(Payment payment, DateTimeOffset now) =>
        payment.MoveTo(PaymentStatus.Unknown, now, "No answer from the biller in time.");
}
