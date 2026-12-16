namespace PayLink.Modules.Payments.Domain;

/// <summary>
/// An Idempotency-Key used for a payment (FR-10, D-08): per actor, for idempotency.ttl_hours.
/// The same key for the same Quote returns that payment's current state; for another Quote it is refused.
/// </summary>
public sealed class PaymentRequestKey
{
    private PaymentRequestKey()
    {
    }

    public Guid ActorId { get; private set; }

    public string Key { get; private set; } = string.Empty;

    /// <summary>What the request asked for: the payment request is "pay this Quote".</summary>
    public Guid QuoteId { get; private set; }

    public Guid PaymentId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static PaymentRequestKey Create(Guid actorId, string key, Guid quoteId, Guid paymentId, DateTimeOffset now) => new()
    {
        ActorId = actorId,
        Key = key,
        QuoteId = quoteId,
        PaymentId = paymentId,
        CreatedAt = now,
    };
}
