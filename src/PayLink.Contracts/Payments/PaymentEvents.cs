using PayLink.SharedKernel.Messaging;

namespace PayLink.Contracts.Payments;

/// <summary>A payment reached Completed: the biller has it and the wallet was charged. Notifications send SMS + push (D-15).</summary>
public sealed record PaymentCompleted(
    Guid PaymentId,
    string Reference,
    Guid CustomerId,
    string BillerCode,
    decimal Amount,
    decimal Fee,
    decimal Total) : IntegrationEvent;

/// <summary>A payment failed at the biller and the held money went back to the wallet (Failed → Refunded).</summary>
public sealed record PaymentFailed(
    Guid PaymentId,
    string Reference,
    Guid CustomerId,
    string BillerCode,
    decimal Total,
    string FailureCode,
    string FailureReason) : IntegrationEvent;
