namespace PayLink.SharedKernel.Messaging;

/// <summary>
/// Publishes integration events (Observer / publish-subscribe).
/// The publisher does not know who listens, and it never waits for listeners:
/// a slow or failing listener (e.g. an SMS provider that is down) cannot block a payment.
/// </summary>
public interface IEventBus
{
    /// <summary>Queues the event and returns. Handlers run later, outside the caller's transaction.</summary>
    ValueTask PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken = default);
}
