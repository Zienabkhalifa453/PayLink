namespace PayLink.Modules.Accounts.Domain;

/// <summary>A wallet's two balances, always computed from its ledger entries (FR-5, US-1.07).</summary>
public readonly record struct Balance(decimal Available, decimal Held)
{
    public static Balance Of(IEnumerable<(BalanceBucket Bucket, decimal Amount)> amounts)
    {
        ArgumentNullException.ThrowIfNull(amounts);

        decimal available = 0m, held = 0m;
        foreach (var (bucket, amount) in amounts)
        {
            if (bucket == BalanceBucket.Available)
            {
                available += amount;
            }
            else
            {
                held += amount;
            }
        }

        return new Balance(available, held);
    }

    public static Balance Of(IEnumerable<LedgerEntry> entries) => Of(entries.Select(e => (e.Bucket, e.Amount)));
}
