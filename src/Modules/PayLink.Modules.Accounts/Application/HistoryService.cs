using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Payments;
using PayLink.Modules.Accounts.Domain;
using PayLink.Modules.Accounts.Infrastructure;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Accounts.Application;

/// <summary>
/// US-1.04 (FR-3): what happened to a user's money, newest first: their top-ups (from this module) and the
/// payments they made as customer or agent (from Payments, through <see cref="IPaymentRecords"/>).
/// </summary>
public sealed class HistoryService(AccountsDbContext db, IPaymentRecords payments)
{
    public const string PaymentType = "PAYMENT";

    public const string TopUpType = "TOP_UP";

    public async Task<Result<IReadOnlyList<HistoryItem>>> GetAsync(Guid userId, int take, CancellationToken ct)
    {
        if (!await db.Users.AnyAsync(u => u.Id == userId, ct))
        {
            return AccountErrors.UserNotFound;
        }

        take = Math.Clamp(take, 1, 200);
        var topUps = await db.TopUps.AsNoTracking()
            .Where(t => db.Wallets.Any(w => w.Id == t.WalletId && w.OwnerId == userId))
            .OrderByDescending(t => t.CreatedAt)
            .Take(take)
            .ToListAsync(ct);
        var paid = await payments.ForPayerAsync(userId, take, ct);

        IReadOnlyList<HistoryItem> items = paid
            .Select(p => new HistoryItem(
                PaymentType, p.Reference, p.PaymentId, p.BillerCode, p.Amount, p.Fee, p.Total, p.Status, p.FailureCode, p.FailureReason, p.CreatedAt))
            .Concat(topUps.Select(t => new HistoryItem(
                TopUpType, t.Reference, null, null, t.Amount, 0m, t.Amount, "Completed", null, null, t.CreatedAt)))
            .OrderByDescending(i => i.At)
            .Take(take)
            .ToList();
        return Result.Success(items);
    }
}

/// <summary>One line of a user's history (US-1.04 AC1).</summary>
/// <param name="Type">PAYMENT or TOP_UP.</param>
/// <param name="Status">A payment's state (Completed, Rejected, Unknown...); a top-up is always Completed.</param>
/// <param name="FailureCode">Why a payment did not go through, e.g. INSUFFICIENT_FUNDS (D-34).</param>
public sealed record HistoryItem(
    string Type,
    string Reference,
    Guid? PaymentId,
    string? BillerCode,
    decimal Amount,
    decimal Fee,
    decimal Total,
    string Status,
    string? FailureCode,
    string? FailureReason,
    DateTimeOffset At);
