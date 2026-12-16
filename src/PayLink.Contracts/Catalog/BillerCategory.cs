namespace PayLink.Contracts.Catalog;

/// <summary>The kind of bill a biller issues. Owned by Biller Catalog; fees are set per category (§2.6).</summary>
public enum BillerCategory
{
    Electricity,
    Water,
    Mobile,
    Internet,
}
