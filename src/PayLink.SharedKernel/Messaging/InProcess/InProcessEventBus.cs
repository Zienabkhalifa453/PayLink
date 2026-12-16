namespace PayLink.SharedKernel.Messaging.InProcess;

/// <summary>Publishes by writing to the in-memory queue; <see cref="InProcessEventDispatcher"/> delivers.</summary>
internal sealed class InProcessEventBus(InProcessEventQueue queue) : IEventBus
{
    public ValueTask PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return queue.Writer.WriteAsync(integrationEvent, cancellationToken);
    }
}
