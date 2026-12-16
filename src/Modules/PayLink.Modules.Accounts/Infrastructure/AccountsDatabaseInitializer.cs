using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Modules.Accounts.Application;

namespace PayLink.Modules.Accounts.Infrastructure;

/// <summary>
/// At startup, when Database:MigrateOnStartup is true: brings the "accounts" schema up to the
/// latest migration, then creates the configured seed users (local runs only).
/// Hosted services start before the API takes requests, so no request ever sees an old schema.
/// </summary>
internal sealed partial class AccountsDatabaseInitializer(
    IServiceProvider services,
    IConfiguration configuration,
    ILogger<AccountsDatabaseInitializer> logger) : IHostedService
{
    // The .NET 8 [LoggerMessage] generator needs the logger in a field.
    private readonly ILogger<AccountsDatabaseInitializer> _logger = logger;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!configuration.GetValue("Database:MigrateOnStartup", false))
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
        LogMigrated(AccountsDbContext.Schema);

        var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
        foreach (var seed in scope.ServiceProvider.GetRequiredService<IOptions<AccountsOptions>>().Value.SeedUsers)
        {
            if (await accounts.SeedUserAsync(seed, cancellationToken))
            {
                LogSeeded(seed.Role, seed.Phone);
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Database schema {Schema} is up to date.")]
    private partial void LogMigrated(string schema);

    [LoggerMessage(Level = LogLevel.Information, Message = "Seed user created: {Role} {Phone}.")]
    private partial void LogSeeded(string role, string phone);
}
