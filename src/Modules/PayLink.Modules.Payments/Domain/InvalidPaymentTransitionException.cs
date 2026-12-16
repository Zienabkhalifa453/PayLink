namespace PayLink.Modules.Payments.Domain;

/// <summary>
/// Thrown when PayLink's own code tries a transition §2.5 does not allow (FR-11),
/// e.g. refunding a payment that is still Unknown. It is a bug, not a business failure.
/// </summary>
public sealed class InvalidPaymentTransitionException(PaymentStatus from, string step)
    : InvalidOperationException($"A payment in state {from} cannot {step}.")
{
    public PaymentStatus From { get; } = from;

    public string Step { get; } = step;
}
