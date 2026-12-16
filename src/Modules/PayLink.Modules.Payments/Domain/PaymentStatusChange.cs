namespace PayLink.Modules.Payments.Domain;

/// <summary>One line of a payment's history (FR-20): which state it left, which it entered, when and why.</summary>
public sealed record PaymentStatusChange(PaymentStatus? From, PaymentStatus To, DateTimeOffset At, string? Reason);
