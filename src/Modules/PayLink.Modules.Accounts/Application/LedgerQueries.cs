using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Accounts;
using PayLink.Modules.Accounts.Domain;
using PayLink.Modules.Accounts.Infrastructure;

namespace PayLink.Modules.Accounts.Application;

/// <summary><see cref="ILedgerQueries"/>: a payment's ledger entries for support (US-9.01).</summary>
internal sealed class LedgerQueries(AccountsDbContext db) : ILedgerQueries
{
    public async Task<IReadOnlyList<PaymentLedgerEntry>> ForPaymentAsync(Guid paymentId, CancellationToken cancellationToken = default)
    {
        var entries = await db.LedgerEntries.AsNoTracking()
            .Where(e => e.PaymentId == paymentId)
            .Join(db.Wallets, e => e.WalletId, w => w.Id, (e, w) => new { Entry = e, w.OwnerId })
            .OrderBy(x => x.Entry.CreatedAt)
            .ThenBy(x => x.Entry.Id)
            .ToListAsync(cancellationToken);

        return entries.ConvertAll(x => new PaymentLedgerEntry(
            x.OwnerId, TypeCode(x.Entry.Type), x.Entry.Bucket.ToString().ToUpperInvariant(), x.Entry.Amount, x.Entry.Reference, x.Entry.CreatedAt));
    }

    public async Task<LedgerTotals> TotalsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default)
    {
        // Only the user's side of each posting counts (the system wallet holds the other side): commission and
        // Reversal credited to a user's wallet, commission clawed back from an agent's wallet.
        var types = new[] { LedgerEntryType.Commission, LedgerEntryType.Reversal, LedgerEntryType.CommissionReversal };
        var sums = await db.LedgerEntries.AsNoTracking()
            .Where(e => e.CreatedAt >= from && e.CreatedAt < to && types.Contains(e.Type))
            .Join(db.Wallets.Where(w => w.OwnerId != null), e => e.WalletId, w => w.Id, (e, _) => e)
            .GroupBy(e => e.Type)
            .Select(g => new { Type = g.Key, Amount = g.Sum(e => e.Amount) })
            .ToListAsync(cancellationToken);

        decimal Sum(LedgerEntryType type) => sums.Where(s => s.Type == type).Sum(s => s.Amount);
        return new LedgerTotals(
            Sum(LedgerEntryType.Commission), Sum(LedgerEntryType.Reversal), -Sum(LedgerEntryType.CommissionReversal));
    }

    /// <summary>The entry type as requirements Appendix B writes it.</summary>
    internal static string TypeCode(LedgerEntryType type) => type switch
    {
        LedgerEntryType.TopUp => "TOPUP",
        LedgerEntryType.Hold => "HOLD",
        LedgerEntryType.Release => "RELEASE",
        LedgerEntryType.Charge => "CHARGE",
        LedgerEntryType.FeeIncome => "FEE_INCOME",
        LedgerEntryType.Commission => "COMMISSION",
        LedgerEntryType.CommissionReversal => "COMMISSION_REVERSAL",
        LedgerEntryType.Reversal => "REVERSAL",
        LedgerEntryType.Adjustment => "ADJUSTMENT",
        _ => type.ToString().ToUpperInvariant(),
    };
}
