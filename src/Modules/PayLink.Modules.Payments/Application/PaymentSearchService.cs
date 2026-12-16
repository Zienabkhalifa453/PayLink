using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Notifications;
using PayLink.Modules.Payments.Domain;
using PayLink.Modules.Payments.Infrastructure;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Payments.Application;

/// <summary>
/// US-9.01 (FR-20): one payment found by its PayLink or biller reference, with everything support needs to
/// answer a complaint: each state change and who made it, the ledger entries, the messages and the biller's answers.
/// </summary>
public sealed class PaymentSearchService(PaymentsDbContext db, ILedgerQueries ledger, INotificationLog notifications)
{
    public async Task<Result<PaymentCase>> FindAsync(string? reference, CancellationToken ct)
    {
        var wanted = reference?.Trim();
        if (string.IsNullOrEmpty(wanted))
        {
            return Error.Validation("reference is required.");
        }

        var payment = await db.Payments.AsNoTracking()
            .Where(p => p.Reference == wanted || p.BillerReference == wanted)
            .OrderBy(p => p.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (payment is null)
        {
            return PaymentErrors.PaymentNotFound;
        }

        var answers = await db.BillerAnswers.AsNoTracking()
            .Where(a => a.PaymentId == payment.Id)
            .OrderBy(a => a.ReceivedAt)
            .Select(a => new BillerAnswerLine(a.Source.ToString(), a.Kind.ToString(), a.Effect.ToString(), a.FailureCode, a.ReceivedAt))
            .ToListAsync(ct);

        return new PaymentCase(
            PaymentView.Of(payment),
            Events(payment),
            await ledger.ForPaymentAsync(payment.Id, ct),
            await notifications.ForPaymentAsync(payment.Id, ct),
            answers);
    }

    /// <summary>
    /// Who made each change: the customer (or agent) started the payment; every later change was made by PayLink
    /// itself (SYSTEM), on a biller's answer, a status inquiry, a time-out or reconciliation (see the biller answers).
    /// </summary>
    private static List<PaymentEvent> Events(Payment payment) =>
        payment.History
            .Select(change => change.From is null
                ? new PaymentEvent(null, change.To.ToString(), payment.AgentId is null ? "CUSTOMER" : "AGENT",
                    payment.AgentId ?? payment.CustomerId, change.At, change.Reason)
                : new PaymentEvent(change.From.ToString(), change.To.ToString(), "SYSTEM", null, change.At, change.Reason))
            .ToList();
}

/// <summary>Everything about one payment, for support (US-9.01).</summary>
public sealed record PaymentCase(
    PaymentView Payment,
    IReadOnlyList<PaymentEvent> Events,
    IReadOnlyList<PaymentLedgerEntry> LedgerEntries,
    IReadOnlyList<NotificationRecord> Notifications,
    IReadOnlyList<BillerAnswerLine> BillerAnswers);

/// <param name="Actor">CUSTOMER or AGENT for the request that started the payment; SYSTEM for every later change.</param>
public sealed record PaymentEvent(string? From, string To, string Actor, Guid? ActorId, DateTimeOffset At, string? Reason);

/// <param name="Source">Reply, LateReply, Callback, StatusQuery or Reconciliation.</param>
public sealed record BillerAnswerLine(string Source, string Kind, string Effect, string? FailureCode, DateTimeOffset ReceivedAt);
