using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Billers;
using PayLink.Modules.Payments.Infrastructure;

namespace PayLink.Modules.Payments.Application;

/// <summary>
/// Moves waiting payments on when their time comes (FR-13):
/// <list type="bullet">
/// <item>no answer by the due time → Unknown (D-12: e.g. TopUpNet sent no callback within 30 minutes);</item>
/// <item>Unknown → a status inquiry at T+1, T+5 and T+15 minutes from entering Unknown (D-30, D-31).
/// After the last one it waits for reconciliation (US-4.06 AC3); it never releases the money by itself (US-4.05 AC4).</item>
/// </list>
/// Run by <see cref="PaymentFollowUpWorker"/>; tests call <see cref="RunDueAsync"/> with a chosen time.
/// </summary>
public sealed class PaymentFollowUpService(
    PaymentsDbContext db,
    BillerResultHandler results,
    IBillerGateway billers,
    IOptionsSnapshot<PaymentsOptions> options)
{
    private const int BatchSize = 100;

    /// <summary>Handles everything due at <paramref name="now"/>; returns how many payments it looked at.</summary>
    public async Task<int> RunDueAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var overdue = await db.FollowUps.AsNoTracking()
            .Where(f => f.ClosedAt == null && f.AnswerDueAt != null && f.AnswerDueAt <= now)
            .OrderBy(f => f.AnswerDueAt)
            .Select(f => f.Reference)
            .Take(BatchSize)
            .ToListAsync(ct);
        foreach (var reference in overdue)
        {
            await results.TimeOutAsync(reference, now, ct);
        }

        var dueRequeries = await db.FollowUps.AsNoTracking()
            .Where(f => f.ClosedAt == null && f.NextRequeryAt != null && f.NextRequeryAt <= now)
            .OrderBy(f => f.NextRequeryAt)
            .Select(f => new { f.PaymentId, f.Reference, f.BillerCode })
            .Take(BatchSize)
            .ToListAsync(ct);
        foreach (var due in dueRequeries)
        {
            if (await ClaimRequeryAsync(due.PaymentId, now, ct))
            {
                // D-31: ask what happened, by reference. The payment itself is never sent again.
                var answer = await billers.QueryStatusAsync(due.BillerCode, due.Reference, ct);
                await results.ApplyAsync(due.Reference, answer, BillerAnswerSource.StatusQuery, ct);
            }
        }

        return overdue.Count + dueRequeries.Count;
    }

    /// <summary>Counts the inquiry before sending it, so two workers (or a crash and a restart) never send more than planned.</summary>
    private async Task<bool> ClaimRequeryAsync(Guid paymentId, DateTimeOffset now, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await PaymentLocks.BeginAsync(db, ct);
        await PaymentLocks.LockFollowUpAsync(db, paymentId, ct);
        var followUp = await db.FollowUps.FirstOrDefaultAsync(f => f.PaymentId == paymentId, ct);
        if (followUp is not { ClosedAt: null, NextRequeryAt: { } next } || next > now)
        {
            return false;
        }

        followUp.CountRequery(options.Value.UnknownRequeryDelaysMinutes);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}
