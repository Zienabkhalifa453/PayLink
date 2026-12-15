using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Fees;
using PayLink.Contracts.Payments;
using PayLink.Modules.Payments.Domain;
using PayLink.Modules.Payments.Infrastructure;
using PayLink.SharedKernel.Messaging;

namespace PayLink.Modules.Payments.Application;

/// <summary>
/// Applies a biller's answer to a payment, wherever it came from: the direct reply, a late reply (D-32),
/// a TopUpNet callback (D-12) or a status inquiry (D-31). The payment row is locked first, so answers for one
/// payment are applied one at a time and the first final answer wins (D-23).
/// Money moves before the new state is saved: capture and release are safe to repeat, so if saving fails
/// the same answer can simply be applied again.
/// </summary>
public sealed partial class BillerResultHandler(
    PaymentsDbContext db,
    IWalletLedger wallets,
    IFeeCalculator fees,
    OutboxSignal outbox,
    IOptionsSnapshot<PaymentsOptions> options,
    TimeProvider clock,
    ILogger<BillerResultHandler> logger) : IBillerResultSink
{
    public async Task<BillerResultEffect> ApplyAsync(
        string reference, BillerAnswer answer, BillerAnswerSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(answer);
        IIntegrationEvent? outcome = null;
        BillerResultEffect effect;
        Payment? payment;

        // Start from the database, not from entities an earlier step of this request still tracks.
        db.ChangeTracker.Clear();
        await using (var transaction = await PaymentLocks.BeginAsync(db, cancellationToken))
        {
            await PaymentLocks.LockPaymentAsync(db, reference, cancellationToken);
            payment = await db.Payments.FirstOrDefaultAsync(p => p.Reference == reference, cancellationToken);
            if (payment is null)
            {
                LogUnknownReference(logger, reference, source);
                return BillerResultEffect.UnknownReference;
            }

            var followUp = await db.FollowUps.FirstOrDefaultAsync(f => f.PaymentId == payment.Id, cancellationToken);
            var now = clock.GetUtcNow();
            (effect, outcome) = answer.Kind switch
            {
                BillerAnswerKind.Confirmed => await ConfirmAsync(payment, followUp, answer, now, cancellationToken),
                BillerAnswerKind.Refused => await RefuseAsync(payment, followUp, answer, now, cancellationToken),
                BillerAnswerKind.Accepted => (Accept(payment, followUp, answer, now), null),
                BillerAnswerKind.NoAnswer when source == BillerAnswerSource.Reply => (TimeOut(payment, followUp, now), null),
                _ => (BillerResultEffect.NoChange, null),
            };

            db.BillerAnswers.Add(BillerAnswerRecord.Of(payment.Id, answer, source, effect, now));

            // ADR-004: the event is saved in the same transaction as the new state, so both are kept or neither.
            if (outcome is not null)
            {
                db.OutboxMessages.Add(OutboxMessage.From(outcome, now));
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        Log(payment, answer, source, effect);

        // The relay sends it; waking it now saves waiting for its next poll.
        if (outcome is not null)
        {
            outbox.Notify();
        }

        return effect;
    }

    /// <summary>
    /// No answer by <see cref="PaymentFollowUp.AnswerDueAt"/>: SentToBiller → Unknown (D-12, FR-13). The money stays held.
    /// Returns false if the payment had moved on in the meantime.
    /// </summary>
    public async Task<bool> TimeOutAsync(string reference, DateTimeOffset now, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await PaymentLocks.BeginAsync(db, cancellationToken);
        await PaymentLocks.LockPaymentAsync(db, reference, cancellationToken);
        var payment = await db.Payments.FirstOrDefaultAsync(p => p.Reference == reference, cancellationToken);
        var followUp = payment is null ? null : await db.FollowUps.FirstOrDefaultAsync(f => f.PaymentId == payment.Id, cancellationToken);
        if (payment is null || TimeOut(payment, followUp, now) != BillerResultEffect.Applied)
        {
            return false;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        LogUnknown(logger, payment.Reference);
        return true;
    }

    private async Task<(BillerResultEffect, IIntegrationEvent?)> ConfirmAsync(
        Payment payment, PaymentFollowUp? followUp, BillerAnswer answer, DateTimeOffset now, CancellationToken ct)
    {
        var result = payment.Complete(answer.BillerReference, now);
        if (result != TransitionResult.Applied)
        {
            return (Effect(result), null);
        }

        // The hold becomes a charge: amount to the biller, fee to PayLink, commission to the agent (D-05).
        var commission = payment.AgentId is null ? 0m : fees.CalculateCommission(payment.Fee);
        var captured = await wallets.CaptureAsync(
            new PaymentCapture(payment.Id, payment.Amount, payment.Fee, payment.AgentId, commission, payment.Reference), ct);
        if (captured.IsFailure)
        {
            // A bug or a damaged ledger, not a business case: roll back and let support look.
            throw new InvalidOperationException($"Capturing payment {payment.Reference} failed: {captured.Error.Code}.");
        }

        followUp?.Close(now);
        return (BillerResultEffect.Applied, new PaymentCompleted(
            payment.Id, payment.Reference, payment.CustomerId, payment.BillerCode, payment.Amount, payment.Fee, payment.Total));
    }

    private async Task<(BillerResultEffect, IIntegrationEvent?)> RefuseAsync(
        Payment payment, PaymentFollowUp? followUp, BillerAnswer answer, DateTimeOffset now, CancellationToken ct)
    {
        var code = answer.FailureCode ?? "BILLER_REFUSED";
        var reason = answer.FailureReason ?? "The biller refused the payment.";
        var result = payment.Fail(code, reason, now);

        // Failed is not final: the hold goes back to the wallet at once (D-10). Checking the status as well
        // finishes a payment left in Failed by an earlier attempt that stopped half way.
        if (result != TransitionResult.Applied && payment.Status != PaymentStatus.Failed)
        {
            return (Effect(result), null);
        }

        var released = await wallets.ReleaseAsync(payment.Id, ct);
        if (released.IsFailure)
        {
            throw new InvalidOperationException($"Releasing the hold of payment {payment.Reference} failed: {released.Error.Code}.");
        }

        payment.MarkRefunded(now);
        followUp?.Close(now);
        return (Effect(result), new PaymentFailed(
            payment.Id, payment.Reference, payment.CustomerId, payment.BillerCode, payment.Total,
            payment.FailureCode ?? code, payment.FailureReason ?? reason));
    }

    /// <summary>TopUpNet accepted the request: the result comes by callback, so wait billers.topupnet.callback_timeout_minutes (D-12).</summary>
    private static BillerResultEffect Accept(Payment payment, PaymentFollowUp? followUp, BillerAnswer answer, DateTimeOffset now)
    {
        if (payment.Status == PaymentStatus.SentToBiller && followUp is not null && answer.ResultExpectedWithin is { } within)
        {
            followUp.ExpectAnswerBy(now + within);
        }

        return BillerResultEffect.NoChange;
    }

    private BillerResultEffect TimeOut(Payment payment, PaymentFollowUp? followUp, DateTimeOffset now)
    {
        // A late answer or a callback may have settled it a moment ago.
        if (payment.Status != PaymentStatus.SentToBiller)
        {
            return BillerResultEffect.NoChange;
        }

        payment.MarkUnknown(now);
        followUp?.EnterUnknown(now, options.Value.UnknownRequeryDelaysMinutes);
        return BillerResultEffect.Applied;
    }

    private static BillerResultEffect Effect(TransitionResult result) => result switch
    {
        TransitionResult.Applied => BillerResultEffect.Applied,
        TransitionResult.IgnoredDuplicate => BillerResultEffect.Duplicate,
        _ => BillerResultEffect.Conflict,
    };

    private void Log(Payment payment, BillerAnswer answer, BillerAnswerSource source, BillerResultEffect effect)
    {
        switch (effect)
        {
            case BillerResultEffect.Duplicate:
                LogDuplicate(logger, payment.Reference, answer.Kind, source);
                break;
            case BillerResultEffect.Conflict:
                LogConflict(logger, payment.Reference, answer.Kind, source, payment.Status);
                break;
            case BillerResultEffect.Applied:
                LogApplied(logger, payment.Reference, answer.Kind, source, payment.Status);
                break;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Payment {Reference}: {Answer} from {Source} applied, now {Status}.")]
    private static partial void LogApplied(ILogger logger, string reference, BillerAnswerKind answer, BillerAnswerSource source, PaymentStatus status);

    [LoggerMessage(Level = LogLevel.Information, Message = "DUPLICATE: payment {Reference} already had this answer ({Answer} from {Source}); ignored.")]
    private static partial void LogDuplicate(ILogger logger, string reference, BillerAnswerKind answer, BillerAnswerSource source);

    [LoggerMessage(Level = LogLevel.Warning, Message = "CONFLICT (INVALID_TRANSITION): {Answer} from {Source} for payment {Reference}, which is {Status}. Nothing changed; support must review it.")]
    private static partial void LogConflict(ILogger logger, string reference, BillerAnswerKind answer, BillerAnswerSource source, PaymentStatus status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "UNKNOWN_REFERENCE: an answer from {Source} names payment {Reference}, which does not exist. Rejected.")]
    private static partial void LogUnknownReference(ILogger logger, string reference, BillerAnswerSource source);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Payment {Reference} got no answer in time and is now Unknown; the money stays held.")]
    private static partial void LogUnknown(ILogger logger, string reference);
}
