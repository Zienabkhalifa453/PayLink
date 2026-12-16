namespace PayLink.Contracts.Catalog;

/// <summary>What Payments needs to know about a biller service. Implemented by the Biller Catalog module.</summary>
public interface IBillerCatalog
{
    /// <summary>The service with its biller, or null if there is no such service.</summary>
    Task<CatalogService?> FindServiceAsync(Guid serviceId, CancellationToken cancellationToken = default);
}

/// <summary>Who decides the amount of a payment.</summary>
public enum AmountEntry
{
    /// <summary>PayLink asks the biller what is owed (electricity, water).</summary>
    BillerSetsAmount,

    /// <summary>The customer types the amount (mobile top-up, D-03).</summary>
    CustomerEntersAmount,
}

/// <param name="MinAmount">The service's smallest bill amount; never below the global minimum (D-02).</param>
/// <param name="MaxAmount">The service's largest bill amount; never above the global maximum (D-02).</param>
/// <param name="Fields">What the customer must enter; the first field is the customer's number at the biller.</param>
public sealed record CatalogService(
    Guid ServiceId,
    string ServiceName,
    string BillerCode,
    string BillerName,
    BillerCategory Category,
    AmountEntry AmountEntry,
    decimal MinAmount,
    decimal MaxAmount,
    bool BillerEnabled,
    bool ServiceEnabled,
    IReadOnlyList<ServiceField> Fields)
{
    /// <summary>Customers may quote and pay it: biller and service are both enabled (US-2.02).</summary>
    public bool IsAvailable => BillerEnabled && ServiceEnabled;
}

/// <param name="Key">The name the client sends, e.g. meterNumber.</param>
/// <param name="Label">What the customer sees, e.g. Meter number.</param>
/// <param name="Pattern">A regular expression the value must match, e.g. ^[0-9]{11}$.</param>
public sealed record ServiceField(string Key, string Label, string Pattern);
