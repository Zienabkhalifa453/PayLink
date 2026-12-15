using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace PayLink.Modules.Payments.Infrastructure;

/// <summary>When Database:MigrateOnStartup is true, brings the "payments" tables up to the latest migration.</summary>
internal sealed partial class PaymentsDatabaseInitializer(
    IServiceProvider services,
    IConfiguration configuration,
    ILogger<PaymentsDatabaseInitializer> logger) : IHostedService
{
    // The .NET 8 [LoggerMessage] generator needs the logger in a field.
    private readonly ILogger<PaymentsDatabaseInitializer> _logger = logger;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!configuration.GetValue("Database:MigrateOnStartup", false))
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PaymentsDbContext>().Database.MigrateAsync(cancellationToken);
        LogMigrated(PaymentsDbContext.Schema);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Database schema {Schema} is up to date.")]
    private partial void LogMigrated(string schema);
}
