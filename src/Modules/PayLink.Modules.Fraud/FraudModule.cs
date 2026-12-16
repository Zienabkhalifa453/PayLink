using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Fraud;
using PayLink.Modules.Fraud.Api;
using PayLink.Modules.Fraud.Application;
using PayLink.Modules.Fraud.Domain;
using PayLink.Modules.Fraud.Infrastructure;
using PayLink.SharedKernel.Modules;

namespace PayLink.Modules.Fraud;

/// <summary>
/// Fraud Checks module.
/// Responsibility: daily limit, velocity and blocked-account checks as a chain of rules; VELOCITY blocks.
/// </summary>
public sealed class FraudModule : IModule
{
    public string Name => "fraud";

    public string DisplayName => "Fraud Checks";

    public IServiceCollection AddModule(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<FraudOptions>().Bind(configuration.GetSection(FraudOptions.SectionName));

        // The connection string is read when the first DbContext is created, so tests can replace it.
        services.AddDbContext<FraudDbContext>((provider, options) => FraudDbContext.Configure(
            options,
            provider.GetRequiredService<IConfiguration>().GetConnectionString("PayLink")
                ?? throw new InvalidOperationException("ConnectionStrings:PayLink is not set.")));

        // Scoped + IOptionsSnapshot: each request reads the current limits, so an edited
        // appsettings.json applies to the next payment without a redeploy (FR-24).
        services.AddScoped(provider => new FraudPolicy(provider.GetRequiredService<IOptionsSnapshot<FraudOptions>>().Value));
        services.AddScoped<IVelocityBlocks, VelocityBlockStore>();
        services.AddScoped<IFraudCheck>(provider => new FraudCheck(
            provider.GetRequiredService<FraudPolicy>(),
            provider.GetRequiredService<IOptionsSnapshot<FraudOptions>>().Value,
            provider.GetRequiredService<IVelocityBlocks>()));

        services.AddHostedService<FraudDatabaseInitializer>();
        return services;
    }

    public IEndpointRouteBuilder MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapFraudEndpoints(DisplayName);
}
