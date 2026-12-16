using PayLink.Contracts.Catalog;

namespace PayLink.Modules.Catalog.Domain;

/// <summary>A company whose bills PayLink collects, e.g. ElectroCo (FR-6).</summary>
public sealed class Biller
{
    private readonly List<BillerService> _services = [];

    private Biller()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Lower-case and unique, e.g. "electroco". It selects the biller's integration adapter.</summary>
    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>Sets the fee rule (§2.6).</summary>
    public BillerCategory Category { get; private set; }

    /// <summary>A disabled biller takes no new Quotes or payments; open payments still finish (D-19).</summary>
    public bool Enabled { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<BillerService> Services => _services;

    public static Biller Create(string code, string name, BillerCategory category, bool enabled, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        Code = code,
        Name = name,
        Category = category,
        Enabled = enabled,
        CreatedAt = now,
        UpdatedAt = now,
    };

    public BillerService AddService(
        string name, AmountEntry amountEntry, decimal minAmount, decimal maxAmount, IEnumerable<(string Key, string Label, string Pattern)> fields, DateTimeOffset now)
    {
        var service = BillerService.Create(Id, name, amountEntry, minAmount, maxAmount, fields, now);
        _services.Add(service);
        UpdatedAt = now;
        return service;
    }

    public void Rename(string name, DateTimeOffset now)
    {
        Name = name;
        UpdatedAt = now;
    }

    public void SetEnabled(bool enabled, DateTimeOffset now)
    {
        Enabled = enabled;
        UpdatedAt = now;
    }
}
