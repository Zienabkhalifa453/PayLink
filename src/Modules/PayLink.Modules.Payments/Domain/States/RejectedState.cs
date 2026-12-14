namespace PayLink.Modules.Payments.Domain.States;

/// <summary>A check failed before any money was held. Final; nothing to release.</summary>
internal sealed class RejectedState : PaymentState
{
    public static readonly RejectedState Instance = new();

    private RejectedState()
    {
    }

    public override PaymentStatus Status => PaymentStatus.Rejected;

    public override bool IsFinal => true;
}
