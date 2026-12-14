namespace PayLink.Contracts.Accounts;

/// <summary>Customer verification level. Owned by Accounts and Wallet; it sets the daily limit (§2.6, FR-2).</summary>
public enum VerificationLevel
{
    Basic,
    Verified,
}
