using Microsoft.Extensions.Diagnostics.HealthChecks;
using MySqlConnector;

namespace PayLink.Api.Health;

/// <summary>
/// Readiness check: the API is only "ready" when it can run a query on MySQL.
/// </summary>
public sealed class MySqlHealthCheck(IConfiguration configuration) : IHealthCheck
{
    public const string ConnectionStringName = "PayLink";

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return HealthCheckResult.Unhealthy($"Connection string '{ConnectionStringName}' is not configured.");
        }

        try
        {
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new MySqlCommand("SELECT 1", connection);
            await command.ExecuteScalarAsync(cancellationToken);
            return HealthCheckResult.Healthy("MySQL is reachable.");
        }
        catch (Exception ex) when (ex is MySqlException or TimeoutException or InvalidOperationException)
        {
            return HealthCheckResult.Unhealthy("MySQL is not reachable.", ex);
        }
    }
}
