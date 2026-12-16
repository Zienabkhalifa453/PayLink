using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Accounts;
using PayLink.Modules.Accounts.Domain;
using PayLink.Modules.Accounts.Infrastructure;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Accounts.Application;

/// <summary>
/// The wallet side of a payment (§2.3), used by the Payments module through <see cref="IWalletLedger"/>.
/// Each call locks the wallet, checks the hold, writes balanced entries and commits, all in one transaction.
/// </summary>
internal sealed class WalletLedger(AccountsDbContext db, TimeProvider clock) : IWalletLedger
{
    public async Task<Result> HoldAsync(FundsHold hold, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hold);
        if (hold.Amount <= 0m)
        {
            return Result.Failure(Error.Validation("A hold must be for a positive amount."));
        }

        var wallet = await db.Wallets.AsNoTracking()
            .FirstOrDefaultAsync(w => w.OwnerId == hold.WalletOwnerId, cancellationToken);
        if (wallet is null)
        {
            return Result.Failure(AccountErrors.WalletNotFound);
        }

        await using var transaction = await Ledger.BeginAsync(db, cancellationToken);
        await Ledger.LockAsync(db, wallet.Id, cancellationToken);

        var existing = await db.Holds.AsNoTracking().FirstOrDefaultAsync(h => h.PaymentId == hold.PaymentId, cancellationToken);
        if (existing is not null)
        {
            // A retry of the same hold changes nothing.
            return existing.WalletId == wallet.Id && existing.Amount == hold.Amount
                ? Result.Success()
                : Result.Failure(AccountErrors.HoldMismatch);
        }

        var balance = await Ledger.BalanceAsync(db, wallet.Id, cancellationToken);
        if (balance.Available < hold.Amount)
        {
            return Result.Failure(AccountErrors.InsufficientFunds);
        }

        var now = clock.GetUtcNow();
        db.Holds.Add(Hold.Place(wallet.Id, hold.PaymentId, hold.Amount, hold.Reference, now));
        db.LedgerEntries.AddRange(Postings.Hold(wallet.Id, hold.PaymentId, hold.Amount, hold.Reference, now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> ReleaseAsync(Guid paymentId, CancellationToken cancellationToken = default)
    {
        await using var transaction = await Ledger.BeginAsync(db, cancellationToken);
        var hold = await LockedHoldAsync(paymentId, cancellationToken);
        if (hold is null)
        {
            return Result.Failure(AccountErrors.HoldNotFound);
        }

        switch (hold.Status)
        {
            case HoldStatus.Released:
                return Result.Success();
            case HoldStatus.Captured:
                return Result.Failure(AccountErrors.HoldAlreadyCaptured);
        }

        var now = clock.GetUtcNow();
        hold.Release(now);
        db.LedgerEntries.AddRange(Postings.Release(hold.WalletId, paymentId, hold.Amount, hold.Reference, now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> CaptureAsync(PaymentCapture capture, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(capture);
        if (capture.Commission < 0m || capture.Commission > capture.Fee)
        {
            return Result.Failure(Error.Validation("The commission must be between 0 and the fee."));
        }

        await using var transaction = await Ledger.BeginAsync(db, cancellationToken);
        var hold = await LockedHoldAsync(capture.PaymentId, cancellationToken);
        if (hold is null)
        {
            return Result.Failure(AccountErrors.HoldNotFound);
        }

        switch (hold.Status)
        {
            case HoldStatus.Captured:
                return Result.Success();
            case HoldStatus.Released:
                return Result.Failure(AccountErrors.HoldAlreadyReleased);
        }

        if (hold.Amount != capture.Amount + capture.Fee)
        {
            return Result.Failure(AccountErrors.HoldMismatch);
        }

        Guid? agentWalletId = null;
        if (capture.AgentId is { } agentId && capture.Commission > 0m)
        {
            var agentWallet = await db.Wallets.AsNoTracking().FirstOrDefaultAsync(w => w.OwnerId == agentId, cancellationToken);
            if (agentWallet is null)
            {
                return Result.Failure(AccountErrors.WalletNotFound);
            }

            agentWalletId = agentWallet.Id;
        }

        var now = clock.GetUtcNow();
        hold.Capture(now);
        db.LedgerEntries.AddRange(Postings.Capture(
            hold.WalletId, capture.PaymentId, capture.Amount, capture.Fee, agentWalletId, capture.Commission, capture.Reference, now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> ReverseAsync(PaymentReversal reversal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reversal);
        if (reversal.Credit <= 0m)
        {
            return Result.Failure(Error.Validation("A Reversal must credit a positive amount."));
        }

        var customerWallet = await db.Wallets.AsNoTracking()
            .FirstOrDefaultAsync(w => w.OwnerId == reversal.CustomerId, cancellationToken);
        if (customerWallet is null)
        {
            return Result.Failure(AccountErrors.WalletNotFound);
        }

        await using var transaction = await Ledger.BeginAsync(db, cancellationToken);
        await Ledger.LockAsync(db, customerWallet.Id, cancellationToken);

        // Done once per payment: a repeated approval finds the entries and moves nothing.
        var done = await db.LedgerEntries.AsNoTracking()
            .AnyAsync(e => e.PaymentId == reversal.PaymentId && e.Type == LedgerEntryType.Reversal, cancellationToken);
        if (done)
        {
            return Result.Success();
        }

        // The commission this payment paid, read from the ledger, so the clawback is exactly what was paid (D-05).
        var commission = await db.LedgerEntries.AsNoTracking()
            .Where(e => e.PaymentId == reversal.PaymentId && e.Type == LedgerEntryType.Commission && e.Amount > 0m)
            .Select(e => new { e.WalletId, e.Amount })
            .FirstOrDefaultAsync(cancellationToken);
        if (commission is not null)
        {
            // The agent may already have spent the commission; the clawback is still taken (the agent then owes it).
            await Ledger.LockAsync(db, commission.WalletId, cancellationToken);
        }

        var now = clock.GetUtcNow();
        db.LedgerEntries.AddRange(Postings.Reversal(
            customerWallet.Id, reversal.PaymentId, reversal.Credit, commission?.WalletId, commission?.Amount ?? 0m, reversal.Reference, now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>Finds the hold and locks its wallet, then reads the hold again so its status is current.</summary>
    private async Task<Hold?> LockedHoldAsync(Guid paymentId, CancellationToken ct)
    {
        var walletId = await db.Holds.AsNoTracking()
            .Where(h => h.PaymentId == paymentId)
            .Select(h => (Guid?)h.WalletId)
            .FirstOrDefaultAsync(ct);
        if (walletId is null)
        {
            return null;
        }

        await Ledger.LockAsync(db, walletId.Value, ct);
        return await db.Holds.FirstAsync(h => h.PaymentId == paymentId, ct);
    }
}
