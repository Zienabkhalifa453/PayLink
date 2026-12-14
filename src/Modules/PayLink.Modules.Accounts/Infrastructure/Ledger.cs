using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Accounts.Domain;

namespace PayLink.Modules.Accounts.Infrastructure;

/// <summary>The two database operations every money movement needs.</summary>
internal static class Ledger
{
    /// <summary>
    /// Locks the wallet row until the current transaction ends (SELECT ... FOR UPDATE).
    /// Any other transaction that wants to move money out of this wallet waits here, so the
    /// balance it then reads already includes our entries: concurrent payments can never
    /// spend the same money twice (hard case #4). Must run inside a transaction.
    /// </summary>
    public static Task LockAsync(AccountsDbContext db, Guid walletId, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM accounts.wallets WHERE id = {walletId} FOR UPDATE", ct);

    /// <summary>Available and held, summed from the ledger by the database (FR-5).</summary>
    public static async Task<Balance> BalanceAsync(AccountsDbContext db, Guid walletId, CancellationToken ct)
    {
        var sums = await db.LedgerEntries.AsNoTracking()
            .Where(e => e.WalletId == walletId)
            .GroupBy(e => e.Bucket)
            .Select(g => new { Bucket = g.Key, Amount = g.Sum(e => e.Amount) })
            .ToListAsync(ct);
        return Balance.Of(sums.Select(s => (s.Bucket, s.Amount)));
    }
}
