namespace PayLink.Modules.Payments.Domain;

/// <summary>Every payment is in exactly one of these states (§2.5).</summary>
public enum PaymentStatus
{
    Initiated,
    FundsHeld,
    SentToBiller,
    Completed,
    Failed,
    Unknown,
    Rejected,
    Refunded,
}
