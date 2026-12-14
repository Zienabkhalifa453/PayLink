using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace PayLink.Api.IntegrationTests.Infrastructure;

/// <summary>The real API without a database: no migrations at startup, so no Docker is needed.</summary>
public sealed class ApiWithoutDatabaseFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseSetting("Database:MigrateOnStartup", "false");
    }
}
