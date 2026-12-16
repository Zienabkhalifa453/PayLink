using PayLink.Contracts.Catalog;

namespace PayLink.Modules.Catalog.Domain;

/// <summary>Something a customer can pay at a biller, e.g. ElectroCo's prepaid electricity, with its input fields and amount range.</summary>
public sealed class BillerService
{
    private readonly List<ServiceInputField> _fields = [];

    private BillerService()
    {
    }

    public Guid Id { get; private set; }

    public Guid BillerId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public AmountEntry AmountEntry { get; private set; }

    /// <summary>Smallest bill amount, without the fee; never below the global minimum (D-02).</summary>
    public decimal MinAmount { get; private set; }

    /// <summary>Largest bill amount, without the fee; never above the global maximum (D-02).</summary>
    public decimal MaxAmount { get; private set; }

    public bool Enabled { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>What the customer enters, in display order. The first field is the customer's number at the biller.</summary>
    public IReadOnlyList<ServiceInputField> Fields => _fields;

    internal static BillerService Create(
        Guid billerId, string name, AmountEntry amountEntry, decimal minAmount, decimal maxAmount,
        IEnumerable<(string Key, string Label, string Pattern)> fields, DateTimeOffset now)
    {
        var service = new BillerService
        {
            Id = Guid.NewGuid(),
            BillerId = billerId,
            Name = name,
            AmountEntry = amountEntry,
            MinAmount = minAmount,
            MaxAmount = maxAmount,
            Enabled = true,
            UpdatedAt = now,
        };
        var position = 0;
        foreach (var (key, label, pattern) in fields)
        {
            service._fields.Add(ServiceInputField.Create(service.Id, ++position, key, label, pattern));
        }

        return service;
    }

    public void Rename(string name, DateTimeOffset now)
    {
        Name = name;
        UpdatedAt = now;
    }

    /// <summary>Applies to new Quotes only: a Quote keeps the range it was made with (US-2.02 AC3).</summary>
    public void SetRange(decimal minAmount, decimal maxAmount, DateTimeOffset now)
    {
        MinAmount = minAmount;
        MaxAmount = maxAmount;
        UpdatedAt = now;
    }

    public void SetEnabled(bool enabled, DateTimeOffset now)
    {
        Enabled = enabled;
        UpdatedAt = now;
    }
}
