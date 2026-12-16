using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace PayLink.Modules.Notifications.Infrastructure;

/// <summary>When Database:MigrateOnStartup is true, brings the "notifications" table up to the latest migration.</summary>
internal sealed partial class NotificationsDatabaseInitializer(
    IServiceProvider services,
    IConfiguration configuration,
    ILogger<NotificationsDatabaseInitializer> logger) : IHostedService
{
    // The .NET 8 [LoggerMessage] generator needs the logger in a field.
    private readonly ILogger<NotificationsDatabaseInitializer> _logger = logger;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!configuration.GetValue("Database:MigrateOnStartup", false))
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<NotificationsDbContext>().Database.MigrateAsync(cancellationToken);
        LogMigrated(NotificationsDbContext.Schema);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Database schema {Schema} is up to date.")]
    private partial void LogMigrated(string schema);
}
