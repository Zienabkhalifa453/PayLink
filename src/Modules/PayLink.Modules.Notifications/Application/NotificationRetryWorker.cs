using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace PayLink.Modules.Notifications.Application;

/// <summary>Runs <see cref="NotificationRetryService"/> every Notifications:PollSeconds (0 = off).</summary>
internal sealed partial class NotificationRetryWorker(
    IServiceScopeFactory scopes,
    IOptions<NotificationsOptions> options,
    TimeProvider clock,
    ILogger<NotificationRetryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = options.Value.PollSeconds;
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
                await scope.ServiceProvider.GetRequiredService<NotificationRetryService>().RunDueAsync(clock.GetUtcNow(), stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One bad round (database restarting...) must not stop the next one.
                LogRoundFailed(logger, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Notification retry round failed; trying again next round.")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);
}
