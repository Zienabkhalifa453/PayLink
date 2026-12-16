using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Payments;
using PayLink.Modules.Reconciliation.Api;
using PayLink.Modules.Reconciliation.Application;
using PayLink.Modules.Reconciliation.Infrastructure;
using PayLink.SharedKernel.Modules;

namespace PayLink.Modules.Reconciliation;

/// <summary>
/// Reconciliation module.
/// Responsibility: the nightly comparison of PayLink's payments with each biller's settlement file (US-10.01).
/// </summary>
public sealed class ReconciliationModule : IModule
{
    public string Name => "reconciliation";

    public string DisplayName => "Reconciliation";

    public IServiceCollection AddModule(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ReconciliationOptions>()
            .Bind(configuration.GetSection(ReconciliationOptions.SectionName))
            .Validate(o => o.UnknownEscalationHours > 0, "Reconciliation:UnknownEscalationHours must be more than 0.")
            .ValidateOnStart();

        // The connection string is read when the first DbContext is created, so tests can replace it.
        services.AddDbContext<ReconciliationDbContext>((provider, options) => ReconciliationDbContext.Configure(
            options,
            provider.GetRequiredService<IConfiguration>().GetConnectionString("PayLink")
                ?? throw new InvalidOperationException("ConnectionStrings:PayLink is not set.")));

        services.AddScoped(provider => new ReconciliationService(
            provider.GetRequiredService<ReconciliationDbContext>(),
            provider.GetRequiredService<IBillerGateway>(),
            provider.GetRequiredService<IPaymentRecords>(),
            provider.GetRequiredService<IBillerResultSink>(),
            provider.GetRequiredService<IOptionsSnapshot<ReconciliationOptions>>()));

        services.AddHostedService<ReconciliationDatabaseInitializer>();
        services.AddHostedService<ReconciliationWorker>();
        return services;
    }

    public IEndpointRouteBuilder MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapReconciliationEndpoints(DisplayName);
}
