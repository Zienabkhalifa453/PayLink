using Microsoft.Extensions.Hosting;

namespace PayLink.SharedKernel.Messaging.InProcess;

/// <summary>
/// Background service that reads events from the in-memory queue and hands each one to the
/// <see cref="IIntegrationEventDispatcher"/>. Events still in the queue are lost if the process stops,
/// which is why the events that matter go through a module's outbox instead (ADR-004).
/// </summary>
internal sealed class InProcessEventDispatcher(InProcessEventQueue queue, IIntegrationEventDispatcher dispatcher) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var integrationEvent in queue.Reader.ReadAllAsync(stoppingToken))
        {
            await dispatcher.DispatchAsync(integrationEvent, stoppingToken);
        }
    }
}
