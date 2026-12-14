using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Modules.Accounts.Domain;
using PayLink.Modules.Accounts.Infrastructure;
using PayLink.SharedKernel.Results;
using PayLink.SharedKernel.Security;

namespace PayLink.Modules.Accounts.Application;

/// <summary>Balances, statements, top-ups and support adjustments (FR-3, FR-4, FR-5).</summary>
public sealed class WalletService(AccountsDbContext db, IOptionsSnapshot<AccountsOptions> options, TimeProvider clock)
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    /// <summary>FR-3: available and held, both summed from the ledger.</summary>
    public async Task<Result<WalletBalance>> GetBalanceAsync(Guid ownerId, CancellationToken ct)
    {
        var wallet = await WalletOfAsync(ownerId, ct);
        if (wallet is null)
        {
            return AccountErrors.WalletNotFound;
        }

        var balance = await Ledger.BalanceAsync(db, wallet.Id, ct);
        return new WalletBalance(ownerId, balance.Available, balance.Held, wallet.Currency);
    }

    /// <summary>The wallet's ledger entries, newest first.</summary>
    public async Task<Result<IReadOnlyList<LedgerLine>>> GetEntriesAsync(Guid ownerId, int skip, int take, CancellationToken ct)
    {
        var wallet = await WalletOfAsync(ownerId, ct);
        if (wallet is null)
        {
            return AccountErrors.WalletNotFound;
        }

        var lines = await db.LedgerEntries.AsNoTracking()
            .Where(e => e.WalletId == wallet.Id)
            .OrderByDescending(e => e.CreatedAt)
            .ThenBy(e => e.Id)
            .Skip(Math.Max(skip, 0))
            .Take(Math.Clamp(take, 1, 200))
            .Select(e => new LedgerLine(e.Reference, e.Type, e.Bucket, e.Amount, e.PaymentId, e.CreatedAt))
            .ToListAsync(ct);
        return lines;
    }

    /// <summary>US-1.05: a customer or agent tops up their own wallet by (simulated) card. No fee (D-07).</summary>
    public async Task<Result<TopUpReceipt>> CardTopUpAsync(Guid userId, string? idempotencyKey, CardTopUpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (CheckTopUp(idempotencyKey, request.Amount) is { } invalid)
        {
            return invalid;
        }

        var requestHash = Hash("CARD", userId, request.Amount);
        return await OnceAsync<TopUpReceipt>(userId, idempotencyKey!, requestHash, async now =>
        {
            var wallet = await WalletOfAsync(userId, ct);
            if (wallet is null)
            {
                return AccountErrors.WalletNotFound;
            }

            if (await IsBlockedAsync(userId, ct))
            {
                return AccountErrors.AccountBlocked;
            }

            var topUp = TopUp.ByCard(wallet.Id, request.Amount, now);
            db.TopUps.Add(topUp);
            db.LedgerEntries.AddRange(Postings.CardTopUp(wallet.Id, request.Amount, topUp.Reference, now));
            await db.SaveChangesAsync(ct);

            var balance = await Ledger.BalanceAsync(db, wallet.Id, ct);
            return new TopUpReceipt(topUp.Id, topUp.Reference, userId, topUp.Amount, topUp.Method, balance.Available, now);
        }, ct);
    }

    /// <summary>
    /// US-1.06: an agent takes cash and tops up a registered customer: the agent's wallet pays,
    /// the customer's wallet gains. The agent's wallet is locked first, so two cash top-ups at once
    /// can never spend the same money twice.
    /// </summary>
    public async Task<Result<TopUpReceipt>> AgentCashTopUpAsync(Guid agentId, string? idempotencyKey, AgentTopUpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.CustomerPhone))
        {
            return Error.Validation("customerPhone is required.");
        }

        if (CheckTopUp(idempotencyKey, request.Amount) is { } invalid)
        {
            return invalid;
        }

        var phone = request.CustomerPhone.Trim();
        var requestHash = Hash("AGENT_CASH", phone, request.Amount);
        return await OnceAsync<TopUpReceipt>(agentId, idempotencyKey!, requestHash, async now =>
        {
            var customer = await db.Users.AsNoTracking()
                .FirstOrDefaultAsync(u => u.Phone == phone && u.Role == Roles.Customer, ct);
            if (customer is null)
            {
                return AccountErrors.CustomerNotFound;
            }

            if (await IsBlockedAsync(customer.Id, ct) || await IsBlockedAsync(agentId, ct))
            {
                return AccountErrors.AccountBlocked;
            }

            var agentWallet = await WalletOfAsync(agentId, ct);
            var customerWallet = await WalletOfAsync(customer.Id, ct);
            if (agentWallet is null || customerWallet is null)
            {
                return AccountErrors.WalletNotFound;
            }

            await Ledger.LockAsync(db, agentWallet.Id, ct);
            var agentBalance = await Ledger.BalanceAsync(db, agentWallet.Id, ct);
            if (agentBalance.Available < request.Amount)
            {
                return AccountErrors.InsufficientFunds;
            }

            var topUp = TopUp.ByAgentCash(customerWallet.Id, request.Amount, agentId, now);
            db.TopUps.Add(topUp);
            db.LedgerEntries.AddRange(
                Postings.AgentCashTopUp(agentWallet.Id, customerWallet.Id, request.Amount, topUp.Reference, now));
            await db.SaveChangesAsync(ct);

            var customerBalance = await Ledger.BalanceAsync(db, customerWallet.Id, ct);
            return new TopUpReceipt(topUp.Id, topUp.Reference, customer.Id, topUp.Amount, topUp.Method, customerBalance.Available, now);
        }, ct);
    }

    /// <summary>US-1.07 AC3, D-13: a correction is a new ADJUSTMENT entry with an audit record, never an edit.</summary>
    public async Task<Result<AdjustmentReceipt>> AdjustAsync(
        Guid staffId, Guid ownerId, string? idempotencyKey, AdjustmentRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return AccountErrors.IdempotencyKeyMissing;
        }

        if (request.Amount == 0m || decimal.Round(request.Amount, 2) != request.Amount)
        {
            return Error.Validation("amount must be a non-zero amount in pounds with at most 2 decimals.");
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return Error.Validation("reason is required.");
        }

        var reason = request.Reason.Trim();
        var requestHash = Hash("ADJUSTMENT", ownerId, request.Amount, reason);
        return await OnceAsync<AdjustmentReceipt>(staffId, idempotencyKey, requestHash, async now =>
        {
            var wallet = await WalletOfAsync(ownerId, ct);
            if (wallet is null)
            {
                return AccountErrors.WalletNotFound;
            }

            await Ledger.LockAsync(db, wallet.Id, ct);
            if (request.Amount < 0m && (await Ledger.BalanceAsync(db, wallet.Id, ct)).Available < -request.Amount)
            {
                return AccountErrors.InsufficientFunds;
            }

            var reference = $"ADJ-{now.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{RandomNumberGenerator.GetHexString(10)}";
            db.LedgerEntries.AddRange(Postings.Adjustment(wallet.Id, request.Amount, reference, now));
            db.AuditRecords.Add(AuditRecord.Create(
                staffId,
                "WALLET_ADJUSTED",
                ownerId,
                reason,
                $"{reference}: {request.Amount.ToString("0.00", CultureInfo.InvariantCulture)} EGP",
                now));
            await db.SaveChangesAsync(ct);

            var balance = await Ledger.BalanceAsync(db, wallet.Id, ct);
            return new AdjustmentReceipt(reference, ownerId, request.Amount, balance.Available, now);
        }, ct);
    }

    private Error? CheckTopUp(string? idempotencyKey, decimal amount)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return AccountErrors.IdempotencyKeyMissing;
        }

        if (decimal.Round(amount, 2) != amount)
        {
            return Error.Validation("amount must have at most 2 decimals.");
        }

        var limits = options.Value.TopUp;
        if (amount < limits.Min)
        {
            return AccountErrors.TopUpBelowMin(limits.Min);
        }

        return amount > limits.Max ? AccountErrors.TopUpAboveMax(limits.Max) : null;
    }

    /// <summary>
    /// Runs a money-moving operation at most once per (actor, Idempotency-Key) (FR-10, D-08).
    /// The key is written first, inside the same transaction as the money movement:
    ///  - a later repeat finds the stored response and moves no money;
    ///  - a repeat that arrives while the first is still running waits on the key's unique index,
    ///    then gets the first request's response;
    ///  - if the operation fails, everything rolls back, the key included, so the client may retry.
    /// </summary>
    private async Task<Result<T>> OnceAsync<T>(
        Guid actorId, string key, string requestHash, Func<DateTimeOffset, Task<Result<T>>> operation, CancellationToken ct)
    {
        key = key.Trim();
        var now = clock.GetUtcNow();
        var existing = await FindRecordAsync(actorId, key, ct);
        if (existing is not null)
        {
            if (existing.CreatedAt > now.AddHours(-options.Value.IdempotencyTtlHours))
            {
                return Replay<T>(existing, requestHash);
            }

            // Older than the TTL: the key may be used again.
            await db.IdempotencyRecords.Where(r => r.ActorId == actorId && r.Key == key).ExecuteDeleteAsync(ct);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var record = IdempotencyRecord.Start(actorId, key, requestHash, now);
        db.IdempotencyRecords.Add(record);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            var winner = await FindRecordAsync(actorId, key, ct);
            return winner is null ? AccountErrors.IdempotencyKeyReused : Replay<T>(winner, requestHash);
        }

        var result = await operation(now);
        if (result.IsFailure)
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            return result;
        }

        record.Complete(JsonSerializer.Serialize(result.Value, _json));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    private Task<IdempotencyRecord?> FindRecordAsync(Guid actorId, string key, CancellationToken ct) =>
        db.IdempotencyRecords.AsNoTracking().FirstOrDefaultAsync(r => r.ActorId == actorId && r.Key == key, ct);

    private static Result<T> Replay<T>(IdempotencyRecord record, string requestHash) =>
        record.RequestHash != requestHash || record.Response is null
            ? AccountErrors.IdempotencyKeyReused
            : JsonSerializer.Deserialize<T>(record.Response, _json)!;

    /// <summary>Amounts are written with 2 decimals, so 500 and 500.00 are the same request.</summary>
    private static string Hash(params object[] parts)
    {
        var text = string.Join('|', parts.Select(p => p is decimal amount
            ? amount.ToString("0.00", CultureInfo.InvariantCulture)
            : Convert.ToString(p, CultureInfo.InvariantCulture)));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private Task<Wallet?> WalletOfAsync(Guid ownerId, CancellationToken ct) =>
        db.Wallets.AsNoTracking().FirstOrDefaultAsync(w => w.OwnerId == ownerId, ct);

    private Task<bool> IsBlockedAsync(Guid userId, CancellationToken ct) =>
        db.AccountBlocks.AnyAsync(b => b.UserId == userId && b.LiftedAt == null, ct);
}
