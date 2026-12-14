using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace PayLink.SharedKernel.Messaging.InProcess;

/// <summary>
/// Background service that reads events from the queue and hands each one to every
/// registered <see cref="IIntegrationEventHandler{TEvent}"/> for its type.
/// Each event gets a fresh DI scope (so handlers can use a scoped DbContext), and a handler
/// that throws is logged and skipped: it never stops the other handlers or the next event.
/// </summary>
internal sealed partial class InProcessEventDispatcher(
    InProcessEventQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<InProcessEventDispatcher> logger) : BackgroundService
{
    private static readonly MethodInfo _handleMethod =
        typeof(InProcessEventDispatcher).GetMethod(nameof(HandleAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var integrationEvent in queue.Reader.ReadAllAsync(stoppingToken))
        {
            await DispatchAsync(integrationEvent, stoppingToken);
        }
    }

    private async Task DispatchAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        var eventType = integrationEvent.GetType();
        var handlerType = typeof(IIntegrationEventHandler<>).MakeGenericType(eventType);

        await using var scope = scopeFactory.CreateAsyncScope();
        foreach (var handler in scope.ServiceProvider.GetServices(handlerType))
        {
            try
            {
                // Calls HandleAsync<TEvent>(handler, event, token) with TEvent = the event's runtime type.
                var task = (Task)_handleMethod.MakeGenericMethod(eventType)
                    .Invoke(null, [handler, integrationEvent, cancellationToken])!;
                await task;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogHandlerFailed(logger, ex, handler!.GetType().Name, eventType.Name, integrationEvent.EventId);
            }
        }
    }

    private static Task HandleAsync<TEvent>(
        IIntegrationEventHandler<TEvent> handler,
        TEvent integrationEvent,
        CancellationToken cancellationToken)
        where TEvent : IIntegrationEvent =>
        handler.HandleAsync(integrationEvent, cancellationToken);

    [LoggerMessage(Level = LogLevel.Error, Message = "Handler {Handler} failed for event {EventType} {EventId}")]
    private static partial void LogHandlerFailed(
        ILogger logger, Exception exception, string handler, string eventType, Guid eventId);
}
