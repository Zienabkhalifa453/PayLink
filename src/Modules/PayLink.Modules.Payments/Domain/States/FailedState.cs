namespace PayLink.Modules.Payments.Domain.States;

/// <summary>The biller refused. Not final: the hold must still be released (D-10). A second refusal is a duplicate.</summary>
internal sealed class FailedState : PaymentState
{
    public static readonly FailedState Instance = new();

    private FailedState()
    {
    }

    public override PaymentStatus Status => PaymentStatus.Failed;

    public override void Refund(Payment payment, DateTimeOffset now) =>
        payment.MoveTo(PaymentStatus.Refunded, now, null);

    public override TransitionResult Decline(Payment payment, string code, string reason, DateTimeOffset now) =>
        TransitionResult.IgnoredDuplicate;
}
