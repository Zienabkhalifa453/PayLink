namespace PayLink.SharedKernel.Messaging.InProcess;

/// <summary>RED STUB (step 11).</summary>
internal sealed class IntegrationEventDispatcher : IIntegrationEventDispatcher
{
    public Task<DispatchResult> DispatchAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
