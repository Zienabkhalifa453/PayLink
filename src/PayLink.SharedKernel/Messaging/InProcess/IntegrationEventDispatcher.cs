using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace PayLink.SharedKernel.Messaging.InProcess;

/// <summary>
/// Hands an event to every registered <see cref="IIntegrationEventHandler{TEvent}"/> for its type, in a fresh
/// DI scope (so handlers can use a scoped DbContext), and waits for all of them. A handler that throws is
/// logged and reported; it never stops the other handlers.
/// </summary>
internal sealed partial class IntegrationEventDispatcher(
    IServiceScopeFactory scopeFactory,
    ILogger<IntegrationEventDispatcher> logger) : IIntegrationEventDispatcher
{
    // The .NET 8 [LoggerMessage] generator needs the logger in a field.
    private readonly ILogger<IntegrationEventDispatcher> _logger = logger;

    private static readonly MethodInfo _handleMethod =
        typeof(IntegrationEventDispatcher).GetMethod(nameof(HandleAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    public async Task<DispatchResult> DispatchAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var eventType = integrationEvent.GetType();
        var handlerType = typeof(IIntegrationEventHandler<>).MakeGenericType(eventType);

        await using var scope = scopeFactory.CreateAsyncScope();
        var handlers = scope.ServiceProvider.GetServices(handlerType).ToList();
        var failed = new List<string>();
        foreach (var handler in handlers)
        {
            try
            {
                // Calls HandleAsync<TEvent>(handler, event, token) with TEvent = the event's runtime type.
                await (Task)_handleMethod.MakeGenericMethod(eventType).Invoke(null, [handler, integrationEvent, cancellationToken])!;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                var name = handler!.GetType().Name;
                failed.Add(name);
                LogHandlerFailed(ex, name, eventType.Name, integrationEvent.EventId);
            }
        }

        return new DispatchResult(handlers.Count, failed);
    }

    private static Task HandleAsync<TEvent>(IIntegrationEventHandler<TEvent> handler, TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : IIntegrationEvent =>
        handler.HandleAsync(integrationEvent, cancellationToken);

    [LoggerMessage(Level = LogLevel.Error, Message = "Handler {Handler} failed for event {EventType} {EventId}")]
    private partial void LogHandlerFailed(Exception exception, string handler, string eventType, Guid eventId);
}
