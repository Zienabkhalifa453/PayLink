namespace PayLink.SharedKernel.Messaging;

/// <summary>
/// Reacts to one type of integration event. A module registers its handlers with
/// <see cref="MessagingServiceCollectionExtensions.AddIntegrationEventHandler{TEvent, THandler}"/>.
/// Handlers must be idempotent: the same event may be delivered more than once.
/// </summary>
public interface IIntegrationEventHandler<in TEvent>
    where TEvent : IIntegrationEvent
{
    Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken);
}
