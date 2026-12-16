using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PayLink.Modules.Accounts.Domain;

namespace PayLink.Modules.Accounts.Infrastructure;

/// <summary>The database operations every money movement needs.</summary>
internal static class Ledger
{
    /// <summary>
    /// Starts a READ COMMITTED transaction. MySQL's default (REPEATABLE READ) keeps the snapshot
    /// from the transaction's first read: after waiting for the wallet lock, the balance query could
    /// still see the old balance and approve a second payment with the same money. With READ COMMITTED
    /// every query sees what other transactions have committed, so the read after the lock is current.
    /// </summary>
    public static Task<IDbContextTransaction> BeginAsync(AccountsDbContext db, CancellationToken ct) =>
        db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

    /// <summary>
    /// Locks the wallet row until the current transaction ends (SELECT ... FOR UPDATE).
    /// Any other transaction that wants to move money out of this wallet waits here, so the
    /// balance it then reads already includes our entries: concurrent payments can never
    /// spend the same money twice (hard case #4). Must run inside a transaction from <see cref="BeginAsync"/>.
    /// </summary>
    public static Task LockAsync(AccountsDbContext db, Guid walletId, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM accounts_wallets WHERE id = {walletId} FOR UPDATE", ct);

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
