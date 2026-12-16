using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.SharedKernel.Messaging.InProcess;

namespace PayLink.SharedKernel.Messaging;

public static class MessagingServiceCollectionExtensions
{
    /// <summary>
    /// Registers the in-process event bus: events are queued in memory and delivered by a
    /// background service in the same process. Called once, by the API host.
    /// </summary>
    public static IServiceCollection AddInProcessEventBus(this IServiceCollection services)
    {
        services.TryAddSingleton<InProcessEventQueue>();
        services.TryAddSingleton<IEventBus, InProcessEventBus>();
        services.TryAddSingleton<IIntegrationEventDispatcher, IntegrationEventDispatcher>();
        services.AddHostedService<InProcessEventDispatcher>();
        return services;
    }

    /// <summary>Subscribes <typeparamref name="THandler"/> to <typeparamref name="TEvent"/>. Called by modules.</summary>
    public static IServiceCollection AddIntegrationEventHandler<TEvent, THandler>(this IServiceCollection services)
        where TEvent : IIntegrationEvent
        where THandler : class, IIntegrationEventHandler<TEvent>
    {
        services.AddScoped<IIntegrationEventHandler<TEvent>, THandler>();
        return services;
    }
}
