using System.Text.Json;

namespace PayLink.SharedKernel.Messaging;

/// <summary>An event as stored in an outbox row: its type name and its JSON.</summary>
public sealed record SerializedEvent(string Type, string Payload);

/// <summary>A stored event that cannot be read back: unknown type, not an event, or damaged JSON.</summary>
public sealed class IntegrationEventFormatException(string message, Exception? innerException = null)
    : Exception(message, innerException);

/// <summary>
/// Turns an integration event into an outbox row's text and back (ADR-004). The type is stored as
/// "Namespace.Type, Assembly", without a version, so rows written by an older build stay readable.
/// Reading only looks at assemblies already loaded and only accepts integration events, so a row can
/// never make PayLink load or create an arbitrary .NET type.
/// </summary>
public static class IntegrationEventSerializer
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public static SerializedEvent Serialize(IIntegrationEvent integrationEvent)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var type = integrationEvent.GetType();
        return new SerializedEvent(
            $"{type.FullName}, {type.Assembly.GetName().Name}",
            JsonSerializer.Serialize(integrationEvent, type, _json));
    }

    public static IIntegrationEvent Deserialize(string type, string payload)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(payload);
        var eventType = Find(type);
        if (eventType is null)
        {
            throw new IntegrationEventFormatException($"Unknown event type '{type}'.");
        }

        if (eventType.IsAbstract || !typeof(IIntegrationEvent).IsAssignableFrom(eventType))
        {
            throw new IntegrationEventFormatException($"'{type}' is not an integration event.");
        }

        try
        {
            return JsonSerializer.Deserialize(payload, eventType, _json) as IIntegrationEvent
                ?? throw new IntegrationEventFormatException($"The payload of '{type}' is empty.");
        }
        catch (JsonException ex)
        {
            throw new IntegrationEventFormatException($"The payload of '{type}' is not valid: {ex.Message}", ex);
        }
    }

    /// <summary>"Full.Name, Assembly[, Version=...]" -> the type, from the assemblies already loaded.</summary>
    private static Type? Find(string type)
    {
        var comma = type.IndexOf(',', StringComparison.Ordinal);
        if (comma <= 0)
        {
            return null;
        }

        var fullName = type[..comma].Trim();
        var assemblyName = type[(comma + 1)..].Split(',')[0].Trim();
        return AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a.GetName().Name == assemblyName)
            .Select(a => a.GetType(fullName, throwOnError: false))
            .FirstOrDefault(t => t is not null);
    }
}
