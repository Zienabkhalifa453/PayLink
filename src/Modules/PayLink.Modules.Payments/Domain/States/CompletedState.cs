namespace PayLink.Modules.Payments.Domain.States;

/// <summary>The biller confirmed. Final. A second confirmation is a duplicate (hard case #6); a refusal is a conflict.</summary>
internal sealed class CompletedState : PaymentState
{
    public static readonly CompletedState Instance = new();

    private CompletedState()
    {
    }

    public override PaymentStatus Status => PaymentStatus.Completed;

    public override bool IsFinal => true;

    public override TransitionResult Confirm(Payment payment, string? billerReference, DateTimeOffset now) =>
        TransitionResult.IgnoredDuplicate;
}
