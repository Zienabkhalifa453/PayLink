namespace PayLink.Modules.Payments.Domain.States;

/// <summary>Created, checks not done yet. Next: FundsHeld (checks and hold passed) or Rejected.</summary>
internal sealed class InitiatedState : PaymentState
{
    public static readonly InitiatedState Instance = new();

    private InitiatedState()
    {
    }

    public override PaymentStatus Status => PaymentStatus.Initiated;

    public override void HoldFunds(Payment payment, DateTimeOffset now) =>
        payment.MoveTo(PaymentStatus.FundsHeld, now, null);

    public override void Reject(Payment payment, string code, string reason, DateTimeOffset now)
    {
        payment.MoveTo(PaymentStatus.Rejected, now, reason);
        payment.RecordFailure(code, reason);
    }
}
