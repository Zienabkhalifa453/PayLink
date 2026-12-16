namespace PayLink.Modules.Payments.Domain.States;

/// <summary>The hold went back to the wallet. Final. A repeated refusal is a duplicate.</summary>
internal sealed class RefundedState : PaymentState
{
    public static readonly RefundedState Instance = new();

    private RefundedState()
    {
    }

    public override PaymentStatus Status => PaymentStatus.Refunded;

    public override bool IsFinal => true;

    public override TransitionResult Decline(Payment payment, string code, string reason, DateTimeOffset now) =>
        TransitionResult.IgnoredDuplicate;
}
