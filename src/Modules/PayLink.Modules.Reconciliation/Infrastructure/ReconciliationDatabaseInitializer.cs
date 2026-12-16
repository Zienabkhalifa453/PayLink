using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace PayLink.Modules.Reconciliation.Infrastructure;

/// <summary>When Database:MigrateOnStartup is true, brings the "reconciliation" tables up to the latest migration.</summary>
internal sealed partial class ReconciliationDatabaseInitializer(
    IServiceProvider services,
    IConfiguration configuration,
    ILogger<ReconciliationDatabaseInitializer> logger) : IHostedService
{
    // The .NET 8 [LoggerMessage] generator needs the logger in a field.
    private readonly ILogger<ReconciliationDatabaseInitializer> _logger = logger;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!configuration.GetValue("Database:MigrateOnStartup", false))
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ReconciliationDbContext>().Database.MigrateAsync(cancellationToken);
        LogMigrated(ReconciliationDbContext.Schema);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Database schema {Schema} is up to date.")]
    private partial void LogMigrated(string schema);
}
