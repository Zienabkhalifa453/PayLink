namespace PayLink.Modules.Catalog.Domain;

/// <summary>One value the customer must enter for a service, e.g. the 11-digit ElectroCo meter number (FR-7).</summary>
public sealed class ServiceInputField
{
    private ServiceInputField()
    {
    }

    public Guid Id { get; private set; }

    public Guid ServiceId { get; private set; }

    /// <summary>Display order, from 1.</summary>
    public int Position { get; private set; }

    /// <summary>The name the client sends, e.g. meterNumber.</summary>
    public string Key { get; private set; } = string.Empty;

    public string Label { get; private set; } = string.Empty;

    /// <summary>A regular expression the value must match.</summary>
    public string Pattern { get; private set; } = string.Empty;

    internal static ServiceInputField Create(Guid serviceId, int position, string key, string label, string pattern) => new()
    {
        Id = Guid.NewGuid(),
        ServiceId = serviceId,
        Position = position,
        Key = key,
        Label = label,
        Pattern = pattern,
    };
}
