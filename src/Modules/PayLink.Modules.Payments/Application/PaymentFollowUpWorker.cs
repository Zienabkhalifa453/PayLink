using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace PayLink.Modules.Payments.Application;

/// <summary>
/// Runs <see cref="PaymentFollowUpService"/> and the stalled-payment recovery (<see cref="PaymentService.RecoverStalledAsync"/>)
/// every Payments:FollowUpPollSeconds (0 = off).
/// </summary>
internal sealed partial class PaymentFollowUpWorker(
    IServiceScopeFactory scopes,
    IOptions<PaymentsOptions> options,
    TimeProvider clock,
    ILogger<PaymentFollowUpWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = options.Value.FollowUpPollSeconds;
        if (seconds <= 0)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<PaymentFollowUpService>().RunDueAsync(clock.GetUtcNow(), stoppingToken);
                await scope.ServiceProvider.GetRequiredService<PaymentService>().RecoverStalledAsync(clock.GetUtcNow(), stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One bad round (database restarting...) must not stop the next one.
                LogRoundFailed(logger, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Payment follow-up round failed; trying again next round.")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);
}
