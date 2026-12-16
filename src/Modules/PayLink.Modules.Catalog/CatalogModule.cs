using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Contracts.Catalog;
using PayLink.Modules.Catalog.Api;
using PayLink.Modules.Catalog.Application;
using PayLink.Modules.Catalog.Infrastructure;
using PayLink.SharedKernel.Modules;

namespace PayLink.Modules.Catalog;

/// <summary>
/// Biller Catalog module.
/// Responsibility: billers, services, required input fields, min and max amounts, active or disabled.
/// </summary>
public sealed class CatalogModule : IModule
{
    public string Name => "catalog";

    public string DisplayName => "Biller Catalog";

    public IServiceCollection AddModule(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CatalogOptions>().Bind(configuration.GetSection(CatalogOptions.GlobalRangeSection));

        // The connection string is read when the first DbContext is created, so tests can replace it.
        services.AddDbContext<CatalogDbContext>((provider, options) => CatalogDbContext.Configure(
            options,
            provider.GetRequiredService<IConfiguration>().GetConnectionString("PayLink")
                ?? throw new InvalidOperationException("ConnectionStrings:PayLink is not set.")));

        services.AddScoped<CatalogManager>();

        // What other modules may use, through PayLink.Contracts.
        services.AddScoped<IBillerCatalog, BillerCatalog>();

        services.AddHostedService<CatalogDatabaseInitializer>();
        return services;
    }

    public IEndpointRouteBuilder MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapCatalogEndpoints(DisplayName);
}
