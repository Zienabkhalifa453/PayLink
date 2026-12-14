namespace PayLink.Modules.Payments.Domain.States;

/// <summary>Amount + fee are held in the wallet. Next: SentToBiller. There is no FundsHeld → Failed (D-09).</summary>
internal sealed class FundsHeldState : PaymentState
{
    public static readonly FundsHeldState Instance = new();

    private FundsHeldState()
    {
    }

    public override PaymentStatus Status => PaymentStatus.FundsHeld;

    public override void SendToBiller(Payment payment, DateTimeOffset now) =>
        payment.MoveTo(PaymentStatus.SentToBiller, now, null);
}
