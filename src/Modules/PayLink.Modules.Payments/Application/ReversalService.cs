using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Audit;
using PayLink.Modules.Payments.Domain;
using PayLink.Modules.Payments.Infrastructure;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Payments.Application;

/// <summary>
/// US-9.03 (FR-27, D-11): the customer asks for a Reversal of a Completed payment; support approves or rejects it.
/// Approval credits the customer from PayLink's adjustments account and claws back an agent's commission through
/// <see cref="IWalletLedger"/>. No biller is called and the payment stays Completed. Every step is audited.
/// </summary>
public sealed class ReversalService(
    PaymentsDbContext db,
    IWalletLedger wallets,
    IAuditTrail audit,
    IOptionsSnapshot<PaymentsOptions> options,
    TimeProvider clock)
{
    public async Task<Result<ReversalView>> RequestAsync(Guid customerId, Guid paymentId, ReversalRequest request, CancellationToken ct)
    {
        var reason = request?.Reason?.Trim();
        if (string.IsNullOrEmpty(reason))
        {
            return Error.Validation("reason is required.");
        }

        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == paymentId, ct);
        if (payment is null)
        {
            return PaymentErrors.PaymentNotFound;
        }

        if (payment.CustomerId != customerId)
        {
            return Error.Forbidden();
        }

        if (payment.Status != PaymentStatus.Completed)
        {
            return PaymentErrors.ReversalNotAllowed;
        }

        if (await db.Reversals.AnyAsync(r => r.PaymentId == paymentId, ct))
        {
            return PaymentErrors.ReversalAlreadyExists;
        }

        var amount = options.Value.ReversalIncludeFee ? payment.Total : payment.Amount;
        var reversal = Reversal.Request(payment, amount, reason, clock.GetUtcNow());
        db.Reversals.Add(reversal);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return PaymentErrors.ReversalAlreadyExists; // A second request at the same moment (unique payment_id).
        }

        await AuditAsync(customerId, "REVERSAL_REQUESTED", reversal, reason, ct);
        return ReversalView.Of(reversal);
    }

    public async Task<Result<ReversalView>> ApproveAsync(Guid staffId, Guid reversalId, CancellationToken ct)
    {
        var reversal = await db.Reversals.FirstOrDefaultAsync(r => r.Id == reversalId, ct);
        if (reversal is null)
        {
            return PaymentErrors.ReversalNotFound;
        }

        if (reversal.Status != ReversalStatus.Requested)
        {
            return PaymentErrors.ReversalNotPending;
        }

        // The ledger moves the money once per payment, so a second approval at the same moment cannot pay twice.
        var moved = await wallets.ReverseAsync(
            new PaymentReversal(reversal.PaymentId, reversal.CustomerId, reversal.Amount, reversal.Reference), ct);
        if (moved.IsFailure)
        {
            return moved.Error;
        }

        reversal.Approve(staffId, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        await AuditAsync(staffId, "REVERSAL_APPROVED", reversal, reversal.Reason, ct);
        return ReversalView.Of(reversal);
    }

    public async Task<Result<ReversalView>> RejectAsync(Guid staffId, Guid reversalId, ReversalRequest request, CancellationToken ct)
    {
        var note = request?.Reason?.Trim();
        if (string.IsNullOrEmpty(note))
        {
            return Error.Validation("reason is required to reject a Reversal.");
        }

        var reversal = await db.Reversals.FirstOrDefaultAsync(r => r.Id == reversalId, ct);
        if (reversal is null)
        {
            return PaymentErrors.ReversalNotFound;
        }

        if (!reversal.Reject(staffId, note, clock.GetUtcNow()))
        {
            return PaymentErrors.ReversalNotPending;
        }

        await db.SaveChangesAsync(ct);
        await AuditAsync(staffId, "REVERSAL_REJECTED", reversal, note, ct);
        return ReversalView.Of(reversal);
    }

    /// <summary>Support's queue: Reversals in one status (REQUESTED by default), oldest first.</summary>
    public async Task<Result<IReadOnlyList<ReversalView>>> ListAsync(string? status, CancellationToken ct)
    {
        var wanted = ReversalStatus.Requested;
        if (!string.IsNullOrWhiteSpace(status) && !Enum.TryParse(status.Trim(), ignoreCase: true, out wanted))
        {
            return Error.Validation("status must be REQUESTED, APPROVED or REJECTED.");
        }

        var reversals = await db.Reversals.AsNoTracking()
            .Where(r => r.Status == wanted)
            .OrderBy(r => r.RequestedAt)
            .Take(200)
            .ToListAsync(ct);
        return reversals.ConvertAll(ReversalView.Of);
    }

    private Task AuditAsync(Guid actorId, string action, Reversal reversal, string reason, CancellationToken ct) =>
        audit.RecordAsync(
            new AuditEntry(
                actorId,
                action,
                reversal.Id,
                reason,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"reversal={reversal.Reference} payment={reversal.PaymentReference} amount={reversal.Amount:0.00}")),
            ct);
}

public sealed record ReversalRequest(string? Reason);

public sealed record ReversalView(
    Guid ReversalId,
    Guid PaymentId,
    string PaymentReference,
    Guid CustomerId,
    string Status,
    decimal Amount,
    string Reason,
    DateTimeOffset RequestedAt,
    Guid? DecidedBy,
    DateTimeOffset? DecidedAt,
    string? DecisionNote)
{
    public static ReversalView Of(Reversal reversal)
    {
        ArgumentNullException.ThrowIfNull(reversal);
        return new ReversalView(
            reversal.Id,
            reversal.PaymentId,
            reversal.PaymentReference,
            reversal.CustomerId,
            reversal.Status.ToString().ToUpperInvariant(),
            reversal.Amount,
            reversal.Reason,
            reversal.RequestedAt,
            reversal.DecidedBy,
            reversal.DecidedAt,
            reversal.DecisionNote);
    }
}
