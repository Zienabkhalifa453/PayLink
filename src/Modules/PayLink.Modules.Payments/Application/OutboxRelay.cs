using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Modules.Payments.Infrastructure;
using PayLink.SharedKernel.Messaging;

namespace PayLink.Modules.Payments.Application;

/// <summary>Wakes the relay as soon as a transaction with an outbox row has committed, instead of at the next poll.</summary>
public sealed class OutboxSignal : IDisposable
{
    private readonly SemaphoreSlim _signal = new(0, 1);

    public void Notify()
    {
        try
        {
            _signal.Release();
        }
        catch (SemaphoreFullException)
        {
            // Already signalled: the relay will look anyway.
        }
    }

    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) => _signal.WaitAsync(timeout, cancellationToken);

    public void Dispose() => _signal.Dispose();
}

/// <summary>
/// One relay round (ADR-004): takes the oldest unsent outbox rows, hands each event to the dispatcher and
/// marks it sent only when every handler has finished. Rows are claimed with FOR UPDATE SKIP LOCKED, so two
/// API instances never send the same row at the same time; READ COMMITTED, so new payments can still add rows.
/// </summary>
internal sealed partial class OutboxSender(
    PaymentsDbContext db,
    IIntegrationEventDispatcher dispatcher,
    IOptions<PaymentsOptions> options,
    TimeProvider clock,
    ILogger<OutboxSender> logger)
{
    // The .NET 8 [LoggerMessage] generator needs the logger in a field.
    private readonly ILogger<OutboxSender> _logger = logger;

    /// <returns>How many rows this round looked at.</returns>
    public async Task<int> SendDueAsync(CancellationToken cancellationToken)
    {
        var maxAttempts = options.Value.OutboxMaxAttempts;
        var batchSize = options.Value.OutboxBatchSize;

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var rows = await db.OutboxMessages
            .FromSql($"SELECT * FROM payments_outbox_messages WHERE published_at IS NULL AND attempts < {maxAttempts} ORDER BY id LIMIT {batchSize} FOR UPDATE SKIP LOCKED")
            .ToListAsync(cancellationToken);

        foreach (var row in rows)
        {
            try
            {
                var result = await dispatcher.DispatchAsync(row.Read(), cancellationToken);
                if (result.Succeeded)
                {
                    row.MarkPublished(clock.GetUtcNow());
                }
                else
                {
                    row.RecordFailure($"Failed handlers: {string.Join(", ", result.FailedHandlers)}");
                }
            }
            catch (IntegrationEventFormatException ex)
            {
                row.RecordFailure(ex.Message);
            }

            if (row.IsParked(maxAttempts))
            {
                LogParked(row.Id, row.EventId, row.LastError);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return rows.Count;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox row {RowId} (event {EventId}) is parked after its last attempt: {Error}")]
    private partial void LogParked(long rowId, Guid eventId, string? error);
}

/// <summary>Runs <see cref="OutboxSender"/> when signalled, and every Payments:OutboxPollMilliseconds anyway (0 = off).</summary>
internal sealed partial class OutboxRelay(
    IServiceScopeFactory scopes,
    OutboxSignal signal,
    IOptions<PaymentsOptions> options,
    ILogger<OutboxRelay> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var poll = TimeSpan.FromMilliseconds(options.Value.OutboxPollMilliseconds);
        if (poll <= TimeSpan.Zero)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // A full batch means there may be more: go again before waiting.
                int looked;
                do
                {
                    await using var scope = scopes.CreateAsyncScope();
                    looked = await scope.ServiceProvider.GetRequiredService<OutboxSender>().SendDueAsync(stoppingToken);
                }
                while (looked == options.Value.OutboxBatchSize);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One bad round (database restarting...) must not stop the next one.
                LogRoundFailed(logger, ex);
            }

            await signal.WaitAsync(poll, stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox relay round failed; trying again next round.")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);
}
