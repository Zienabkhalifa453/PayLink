using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Payments;
using PayLink.Modules.Payments.Domain;

namespace PayLink.Modules.Payments.Infrastructure;

/// <summary><see cref="IPaymentRecords"/>: read-only, for the nightly reconciliation (US-10.01) and the history (US-1.04).</summary>
internal sealed class PaymentRecords(PaymentsDbContext db) : IPaymentRecords
{
    public async Task<IReadOnlyList<PaymentRecord>> ForBillerAsync(
        string billerCode, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default)
    {
        var payments = await db.Payments.AsNoTracking()
            .Where(p => p.BillerCode == billerCode && p.CreatedAt >= from && p.CreatedAt < to && p.Status != PaymentStatus.Rejected)
            .OrderBy(p => p.CreatedAt)
            .Select(p => new { p.Id, p.Reference, p.BillerCode, p.Amount, p.Status, p.CreatedAt })
            .ToListAsync(cancellationToken);

        return payments.ConvertAll(p => new PaymentRecord(p.Id, p.Reference, p.BillerCode, p.Amount, ToRecordStatus(p.Status), p.CreatedAt));
    }

    public async Task<IReadOnlyList<string>> BillersWithPaymentsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default) =>
        await db.Payments.AsNoTracking()
            .Where(p => p.CreatedAt >= from && p.CreatedAt < to && p.Status != PaymentStatus.Rejected)
            .Select(p => p.BillerCode)
            .Distinct()
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PayerPaymentRecord>> ForPayerAsync(Guid userId, int take, CancellationToken cancellationToken = default)
    {
        var payments = await db.Payments.AsNoTracking()
            .Where(p => p.CustomerId == userId || p.AgentId == userId)
            .OrderByDescending(p => p.CreatedAt)
            .Take(Math.Clamp(take, 1, 200))
            .ToListAsync(cancellationToken);

        return payments.ConvertAll(p => new PayerPaymentRecord(
            p.Id, p.Reference, p.CustomerId, p.AgentId, p.BillerCode, p.AccountNumber, p.Amount, p.Fee, p.Total,
            p.Status.ToString(), p.FailureCode, p.FailureReason, p.CreatedAt));
    }

    private static PaymentRecordStatus ToRecordStatus(PaymentStatus status) => status switch
    {
        PaymentStatus.Unknown => PaymentRecordStatus.Unknown,
        PaymentStatus.Completed => PaymentRecordStatus.Completed,
        PaymentStatus.Failed or PaymentStatus.Refunded => PaymentRecordStatus.Refunded,
        _ => PaymentRecordStatus.InProgress,
    };
}
