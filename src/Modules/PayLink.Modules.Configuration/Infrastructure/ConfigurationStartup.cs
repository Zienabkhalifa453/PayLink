using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace PayLink.Modules.Configuration.Infrastructure;

/// <summary>
/// At start-up: brings the "configuration" table up to date (when Database:MigrateOnStartup is true) and loads the
/// admins' values. Then, every Configuration:ReloadSeconds, reloads them, so a change made on another API instance
/// arrives here too (0 = only at start-up and after a change made here).
/// </summary>
internal sealed partial class ConfigurationStartup(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    IOptions<ConfigurationOptions> options,
    ILogger<ConfigurationStartup> logger) : BackgroundService
{
    // The .NET 8 [LoggerMessage] generator needs the logger in a field.
    private readonly ILogger<ConfigurationStartup> _logger = logger;

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        // Before the API takes requests: the first Quote already uses the admins' fees.
        if (configuration.GetValue("Database:MigrateOnStartup", false))
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ConfigurationDbContext>().Database.MigrateAsync(cancellationToken);
            LogMigrated(ConfigurationDbContext.Schema);
        }

        await ReloadAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = options.Value.ReloadSeconds;
        if (seconds <= 0)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await ReloadAsync(stoppingToken);
        }
    }

    private async Task ReloadAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<SettingsReloader>().ReloadAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The database is not reachable yet: appsettings.json values stay in force until the next round.
            LogReloadFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Database schema {Schema} is up to date.")]
    private partial void LogMigrated(string schema);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not load the admins' settings; the configured values stay in force.")]
    private partial void LogReloadFailed(Exception exception);
}

/// <summary>Bound from the "Configuration" section.</summary>
public sealed class ConfigurationOptions
{
    public const string SectionName = "Configuration";

    /// <summary>How often each API instance reloads the admins' values (0 = never on a timer).</summary>
    public int ReloadSeconds { get; set; } = 30;
}
