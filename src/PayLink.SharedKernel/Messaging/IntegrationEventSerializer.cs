namespace PayLink.SharedKernel.Messaging;

/// <summary>An event as stored in an outbox row: its type name and its JSON.</summary>
public sealed record SerializedEvent(string Type, string Payload);

/// <summary>A stored event that cannot be read back: unknown type, not an event, or damaged JSON.</summary>
public sealed class IntegrationEventFormatException(string message, Exception? innerException = null)
    : Exception(message, innerException);

/// <summary>RED STUB (step 11).</summary>
public static class IntegrationEventSerializer
{
    public static SerializedEvent Serialize(IIntegrationEvent integrationEvent) => throw new NotImplementedException();

    public static IIntegrationEvent Deserialize(string type, string payload) => throw new NotImplementedException();
}
