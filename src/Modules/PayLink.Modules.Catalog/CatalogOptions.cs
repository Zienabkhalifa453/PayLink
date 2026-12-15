namespace PayLink.Modules.Catalog;

/// <summary>Catalog settings.</summary>
public sealed class CatalogOptions
{
    /// <summary>
    /// The global single-payment range (limits.payment.min / max, §2.6). It is the same setting the
    /// Fraud module enforces, so it is read from that section: a service range may only narrow it (D-02).
    /// </summary>
    public const string GlobalRangeSection = "Fraud:PaymentAmount";

    public decimal Min { get; set; }

    public decimal Max { get; set; }
}
