using PayLink.SharedKernel.Messaging;

namespace PayLink.Modules.Payments.Domain;

/// <summary>
/// Transactional outbox (ADR-004): an integration event saved in the same transaction as the payment change
/// that caused it, so the change and its event are kept or lost together. The relay sends it afterwards
/// and marks it; a row that keeps failing is parked after Payments:OutboxMaxAttempts and left for support.
/// Sending is at least once: consumers ignore an EventId they have already handled.
/// </summary>
public sealed class OutboxMessage
{
    public const int MaxErrorLength = 1000;

    private OutboxMessage()
    {
    }

    /// <summary>Given by the database in insert order: the relay sends rows in this order.</summary>
    public long Id { get; private set; }

    public Guid EventId { get; private set; }

    /// <summary>"Namespace.Type, Assembly" of the event.</summary>
    public string Type { get; private set; } = "";

    public string Payload { get; private set; } = "";

    public DateTimeOffset OccurredAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    /// <summary>Send attempts, the successful one included.</summary>
    public int Attempts { get; private set; }

    public string? LastError { get; private set; }

    public static OutboxMessage From(IIntegrationEvent integrationEvent, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var stored = IntegrationEventSerializer.Serialize(integrationEvent);
        var message = Raw(integrationEvent.EventId, stored.Type, stored.Payload, now);
        message.OccurredAt = integrationEvent.OccurredAt;
        return message;
    }

    /// <summary>A row as text, without checking that it can be read back (used to test damaged rows).</summary>
    public static OutboxMessage Raw(Guid eventId, string type, string payload, DateTimeOffset now) => new()
    {
        EventId = eventId,
        Type = type,
        Payload = payload,
        OccurredAt = now,
        CreatedAt = now,
    };

    /// <summary>The event again. Throws <see cref="IntegrationEventFormatException"/> for a row that cannot be read.</summary>
    public IIntegrationEvent Read() => IntegrationEventSerializer.Deserialize(Type, Payload);

    public void MarkPublished(DateTimeOffset now)
    {
        Attempts++;
        PublishedAt = now;
        LastError = null;
    }

    public void RecordFailure(string error)
    {
        ArgumentNullException.ThrowIfNull(error);
        Attempts++;
        LastError = error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;
    }

    /// <summary>Not sent, and no attempts left: the relay skips it.</summary>
    public bool IsParked(int maxAttempts) => PublishedAt is null && Attempts >= maxAttempts;
}
