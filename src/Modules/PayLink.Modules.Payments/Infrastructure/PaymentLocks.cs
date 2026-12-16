using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace PayLink.Modules.Payments.Infrastructure;

/// <summary>The transactions and row locks that keep concurrent payment steps apart.</summary>
internal static class PaymentLocks
{
    /// <summary>READ COMMITTED, so a read after waiting for a lock sees what the other transaction committed (see Accounts' Ledger).</summary>
    public static Task<IDbContextTransaction> BeginAsync(PaymentsDbContext db, CancellationToken ct) =>
        db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

    /// <summary>
    /// Creates the customer's lock row if it is missing. Run OUTSIDE a transaction: inside one, two requests
    /// that both find the row would each keep a shared lock on it and then deadlock asking for the exclusive one.
    /// </summary>
    public static Task EnsurePayerAsync(PaymentsDbContext db, Guid customerId, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"INSERT IGNORE INTO payments_payer_locks (customer_id) VALUES ({customerId})", ct);

    /// <summary>One payment of this customer at a time passes the fraud checks and the hold (US-4.07 AC2).</summary>
    public static Task LockPayerAsync(PaymentsDbContext db, Guid customerId, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT customer_id FROM payments_payer_locks WHERE customer_id = {customerId} FOR UPDATE", ct);

    /// <summary>One answer at a time per payment: a callback and a late reply can't both apply (D-23: the first final answer wins).</summary>
    public static Task LockPaymentAsync(PaymentsDbContext db, string reference, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT id FROM payments_bill_payments WHERE reference = {reference} FOR UPDATE", ct);

    /// <summary>Two workers never send the same status inquiry.</summary>
    public static Task LockFollowUpAsync(PaymentsDbContext db, Guid paymentId, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT payment_id FROM payments_follow_ups WHERE payment_id = {paymentId} FOR UPDATE", ct);
}
