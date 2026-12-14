namespace PayLink.SharedKernel.Messaging;

/// <summary>
/// A fact one module publishes so that other modules can react without referencing it,
/// e.g. "PaymentCompleted" makes Notifications send an SMS. Events are named in the past tense.
/// </summary>
public interface IIntegrationEvent
{
    /// <summary>Unique id, so a consumer can ignore an event it has already handled.</summary>
    Guid EventId { get; }

    DateTimeOffset OccurredAt { get; }
}

/// <summary>Convenience base record that fills in <see cref="EventId"/> and <see cref="OccurredAt"/>.</summary>
public abstract record IntegrationEvent : IIntegrationEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();

    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;
}
