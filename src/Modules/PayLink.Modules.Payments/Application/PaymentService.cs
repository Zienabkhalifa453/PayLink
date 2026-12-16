using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Catalog;
using PayLink.Contracts.Fraud;
using PayLink.Modules.Payments.Domain;
using PayLink.Modules.Payments.Infrastructure;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Payments.Application;

/// <summary>
/// Pays a Quote (US-4.01): Initiated → checks → FundsHeld → SentToBiller → the biller's answer.
/// Every money-moving request needs an Idempotency-Key; a repeat gets the first payment's current state (FR-10, D-08).
/// </summary>
public sealed class PaymentService(
    PaymentsDbContext db,
    IBillerCatalog catalog,
    IAccountDirectory accounts,
    IFraudCheck fraud,
    IWalletLedger wallets,
    IBillerGateway billers,
    BillerResultHandler results,
    IServiceScopeFactory scopes,
    IOptionsSnapshot<PaymentsOptions> options,
    TimeProvider clock)
{
    /// <summary>D-01: what counts toward today's limit. Rejected, Failed and Refunded payments took no money.</summary>
    private static readonly PaymentStatus[] _countedToday =
        [PaymentStatus.FundsHeld, PaymentStatus.SentToBiller, PaymentStatus.Unknown, PaymentStatus.Completed];

    public async Task<Result<PaymentView>> PayAsync(Guid actorId, string? idempotencyKey, PayRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return PaymentErrors.IdempotencyKeyMissing;
        }

        var key = idempotencyKey.Trim();
        if (key.Length > 100)
        {
            return Error.Validation("The Idempotency-Key has at most 100 characters.");
        }

        if (request.QuoteId is not { } quoteId)
        {
            return Error.Validation("quoteId is required.");
        }

        // 1. A repeat of an earlier request: no new payment, just its current state (hard case #1).
        var now = clock.GetUtcNow();
        var earlier = await FindKeyAsync(actorId, key, ct);
        if (earlier is not null)
        {
            if (earlier.CreatedAt > now.AddHours(-options.Value.IdempotencyTtlHours))
            {
                return await ReplayAsync(earlier, quoteId, ct);
            }

            // Older than the TTL: the key may be used again.
            await db.RequestKeys.Where(k => k.ActorId == actorId && k.Key == key).ExecuteDeleteAsync(ct);
        }

        // The customer pays their own Quote; an agent pays the Quotes the agent asked for (US-7.01).
        var quote = await db.Quotes.AsNoTracking().FirstOrDefaultAsync(
            q => q.Id == quoteId && (q.AgentId == actorId || (q.AgentId == null && q.CustomerId == actorId)), ct);
        if (quote is null)
        {
            return PaymentErrors.QuoteNotFound;
        }

        // 2. Key, payment and the claim on the Quote are saved together, or not at all.
        var payment = Payment.Initiate(
            new NewPayment(quote.CustomerId, quote.AgentId, quote.ServiceId, quote.BillerCode, quote.AccountNumber, quote.Amount, quote.Fee), now);
        await using (var transaction = await PaymentLocks.BeginAsync(db, ct))
        {
            db.RequestKeys.Add(PaymentRequestKey.Create(actorId, key, quoteId, payment.Id, now));
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation())
            {
                // The same key arrived twice at once: the first one wins, this one reports on it.
                await transaction.RollbackAsync(ct);
                db.ChangeTracker.Clear();
                var winner = await FindKeyAsync(actorId, key, ct);
                return winner is null ? PaymentErrors.IdempotencyKeyReused : await ReplayAsync(winner, quoteId, ct);
            }

            var claimed = await db.Database.ExecuteSqlAsync(
                $"UPDATE payments_quotes SET payment_id = {payment.Id} WHERE id = {quoteId} AND payment_id IS NULL", ct);
            if (claimed == 0)
            {
                await transaction.RollbackAsync(ct);
                db.ChangeTracker.Clear();
                return PaymentErrors.QuoteAlreadyUsed;
            }

            db.Payments.Add(payment);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        // 3. The payment exists now: finish it even if the client hangs up.
        await ProcessAsync(payment.Id, quote, CancellationToken.None);
        return await GetAsync(payment.Id, CancellationToken.None);
    }

    /// <summary>
    /// Finishes payments whose request stopped half-way (the process stopped), once nothing has happened to them for
    /// Payments:StalledPaymentSeconds. Initiated never reached the biller: it is Rejected (PAYMENT_INTERRUPTED) and a
    /// hold, if one was made, is released. FundsHeld passed its checks and cannot fail (D-09): it is sent to the biller now.
    /// Run by the follow-up worker; returns how many payments it looked at.
    /// </summary>
    public async Task<int> RecoverStalledAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var before = now.AddSeconds(-options.Value.StalledPaymentSeconds);
        var stalled = await db.Payments.AsNoTracking()
            .Where(p => (p.Status == PaymentStatus.Initiated || p.Status == PaymentStatus.FundsHeld) && p.UpdatedAt <= before)
            .OrderBy(p => p.UpdatedAt)
            .Select(p => new { p.Id, p.CustomerId, p.Status })
            .Take(100)
            .ToListAsync(ct);
        foreach (var payment in stalled)
        {
            if (payment.Status == PaymentStatus.Initiated)
            {
                await InterruptAsync(payment.Id, payment.CustomerId, ct);
            }
            else
            {
                await SendAsync(payment.Id, payment.CustomerId, CancellationToken.None);
            }
        }

        return stalled.Count;
    }

    /// <summary>A payment, for its customer or for staff (checked by the caller).</summary>
    public async Task<Result<PaymentView>> GetAsync(Guid paymentId, CancellationToken ct)
    {
        var view = await ViewAsync(paymentId, ct);
        return view is null ? PaymentErrors.PaymentNotFound : Result.Success(view);
    }

    private async Task ProcessAsync(Guid paymentId, Quote quote, CancellationToken ct)
    {
        var now = clock.GetUtcNow();

        // a. US-4.01 AC2: the Quote must still be valid.
        if (quote.IsExpiredAt(now))
        {
            await RejectAsync(paymentId, PaymentErrors.QuoteExpired, ct);
            return;
        }

        // b. US-4.01 AC4, D-09: a biller disabled after the Quote is caught before the hold.
        var service = await catalog.FindServiceAsync(quote.ServiceId, ct);
        if (service is not { IsAvailable: true })
        {
            await RejectAsync(paymentId, PaymentErrors.BillerDisabled, ct);
            return;
        }

        var account = await accounts.FindAsync(quote.CustomerId, ct);
        if (account is null)
        {
            await RejectAsync(paymentId, PaymentErrors.AccountNotFound, ct);
            return;
        }

        // c. Fraud chain, then the hold (D-37), one payment of this customer at a time (US-4.07).
        if (!await CheckAndHoldAsync(paymentId, quote, account, ct))
        {
            return;
        }

        // d. Send it.
        await SendAsync(paymentId, quote.CustomerId, ct);
    }

    /// <summary>
    /// FundsHeld → SentToBiller, then the biller's answer. The step is claimed under the payer lock, so the request and
    /// the stalled-payment recovery never both send one payment. The follow-up makes sure it never waits for ever.
    /// </summary>
    private async Task SendAsync(Guid paymentId, Guid customerId, CancellationToken ct)
    {
        await PaymentLocks.EnsurePayerAsync(db, customerId, ct);
        db.ChangeTracker.Clear();
        Payment payment;
        await using (var transaction = await PaymentLocks.BeginAsync(db, ct))
        {
            await PaymentLocks.LockPayerAsync(db, customerId, ct);
            payment = await db.Payments.FirstAsync(p => p.Id == paymentId, ct);
            if (payment.Status != PaymentStatus.FundsHeld)
            {
                return; // Already sent (or finished) by someone else.
            }

            var now = clock.GetUtcNow();
            payment.MarkSentToBiller(now);
            db.FollowUps.Add(PaymentFollowUp.Start(payment, now.AddSeconds(options.Value.ReplyDueSeconds)));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        var reference = payment.Reference;
        var answer = await billers.SendPaymentAsync(
            new BillerPayment(payment.BillerCode, reference, payment.AccountNumber, payment.Amount),
            lateAnswer => ApplyLateAnswerAsync(reference, lateAnswer),
            ct);
        await results.ApplyAsync(reference, answer, BillerAnswerSource.Reply, ct);
    }

    /// <summary>An Initiated payment whose request stopped: release a hold if the request made one, then reject it.</summary>
    private async Task InterruptAsync(Guid paymentId, Guid customerId, CancellationToken ct)
    {
        await PaymentLocks.EnsurePayerAsync(db, customerId, ct);
        db.ChangeTracker.Clear();
        await using var transaction = await PaymentLocks.BeginAsync(db, ct);
        await PaymentLocks.LockPayerAsync(db, customerId, ct);
        var payment = await db.Payments.FirstAsync(p => p.Id == paymentId, ct);
        if (payment.Status != PaymentStatus.Initiated)
        {
            return; // The request finished after all.
        }

        // Safe to repeat: a released hold stays released; no hold means the request stopped before the hold.
        var released = await wallets.ReleaseAsync(paymentId, ct);
        if (released.IsFailure && released.Error.Code != "HOLD_NOT_FOUND")
        {
            throw new InvalidOperationException($"Could not release the hold of stalled payment {payment.Reference}: {released.Error.Code}.");
        }

        payment.Reject(PaymentErrors.Interrupted.Code, PaymentErrors.Interrupted.Message, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private async Task<bool> CheckAndHoldAsync(Guid paymentId, Quote quote, AccountStanding account, CancellationToken ct)
    {
        await PaymentLocks.EnsurePayerAsync(db, quote.CustomerId, ct);

        db.ChangeTracker.Clear();
        await using var transaction = await PaymentLocks.BeginAsync(db, ct);
        await PaymentLocks.LockPayerAsync(db, quote.CustomerId, ct);

        var now = clock.GetUtcNow();
        var windows = fraud.WindowsAt(now);
        var others = db.Payments.Where(p => p.CustomerId == quote.CustomerId && p.Id != paymentId);
        var spentToday = await others
            .Where(p => p.CreatedAt >= windows.StartOfDay && _countedToday.Contains(p.Status))
            .SumAsync(p => (decimal?)p.Total, ct) ?? 0m;

        // D-14: every payment created counts, rejected ones too; replays never create one.
        var recentPayments = await others.CountAsync(p => p.CreatedAt >= windows.VelocityWindowStart, ct);

        var payment = await db.Payments.FirstAsync(p => p.Id == paymentId, ct);
        var check = await fraud.CheckAsync(new FraudCheckRequest
        {
            CustomerId = quote.CustomerId,
            VerificationLevel = account.VerificationLevel,
            AccountBlocked = account.Blocked,
            Amount = quote.Amount,
            Fee = quote.Fee,
            SpentToday = spentToday,
            PaymentsInVelocityWindow = recentPayments,
            ServiceMinAmount = quote.ServiceMinAmount,
            ServiceMaxAmount = quote.ServiceMaxAmount,
            Now = now,
        }, ct);

        // The funds are checked last, by the hold itself (D-37); a failed hold moves no money.
        var result = check.IsSuccess
            ? await wallets.HoldAsync(new FundsHold(paymentId, quote.AgentId ?? quote.CustomerId, payment.Total, payment.Reference), ct)
            : check;
        if (result.IsFailure)
        {
            payment.Reject(result.Error.Code, result.Error.Message, now);
        }
        else
        {
            payment.MarkFundsHeld(now);
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return result.IsSuccess;
    }

    private async Task RejectAsync(Guid paymentId, Error error, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var payment = await db.Payments.FirstAsync(p => p.Id == paymentId, ct);
        payment.Reject(error.Code, error.Message, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
    }

    /// <summary>D-32: runs after this request has ended, so it needs its own scope (and DbContext).</summary>
    private async Task ApplyLateAnswerAsync(string reference, BillerAnswer answer)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<BillerResultHandler>()
            .ApplyAsync(reference, answer, BillerAnswerSource.LateReply);
    }

    private async Task<Result<PaymentView>> ReplayAsync(PaymentRequestKey earlier, Guid quoteId, CancellationToken ct)
    {
        if (earlier.QuoteId != quoteId)
        {
            return PaymentErrors.IdempotencyKeyReused; // US-4.02 AC3.
        }

        var view = await ViewAsync(earlier.PaymentId, ct);
        return view is null ? PaymentErrors.PaymentNotFound : Result.Success(view);
    }

    private Task<PaymentRequestKey?> FindKeyAsync(Guid actorId, string key, CancellationToken ct) =>
        db.RequestKeys.AsNoTracking().FirstOrDefaultAsync(k => k.ActorId == actorId && k.Key == key, ct);

    private async Task<PaymentView?> ViewAsync(Guid paymentId, CancellationToken ct)
    {
        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == paymentId, ct);
        return payment is null ? null : PaymentView.Of(payment);
    }
}
