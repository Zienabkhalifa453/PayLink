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
