namespace PayLink.SharedKernel.Messaging;

/// <summary>Hands one event to every handler of its type and waits until they have all finished.</summary>
public interface IIntegrationEventDispatcher
{
    Task<DispatchResult> DispatchAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken);
}

/// <param name="Handlers">How many handlers the event had.</param>
/// <param name="FailedHandlers">The handlers that threw, by class name.</param>
public sealed record DispatchResult(int Handlers, IReadOnlyList<string> FailedHandlers)
{
    public bool Succeeded => FailedHandlers.Count == 0;
}
