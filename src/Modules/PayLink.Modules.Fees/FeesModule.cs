using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Fees;
using PayLink.Modules.Fees.Application;
using PayLink.SharedKernel.Modules;

namespace PayLink.Modules.Fees;

/// <summary>
/// Fees and Commissions module.
/// Responsibility: fee calculation (fixed, percentage, tiered, promotion) and agent commission.
/// </summary>
public sealed class FeesModule : IModule
{
    public string Name => "fees";

    public string DisplayName => "Fees and Commissions";

    public IServiceCollection AddModule(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<FeesOptions>().Bind(configuration.GetSection(FeesOptions.SectionName));

        // Scoped + IOptionsSnapshot: each request reads the current fee rules, so an edited
        // appsettings.json applies to the next quote without a redeploy (FR-24).
        services.AddScoped<IFeeCalculator>(provider => new FeeCalculator(
            provider.GetRequiredService<IOptionsSnapshot<FeesOptions>>().Value,
            provider.GetRequiredService<TimeProvider>()));
        return services;
    }

    public IEndpointRouteBuilder MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        // Fees are shown inside the payment inquiry (Quote), so this module has no endpoints of its own yet.
        return endpoints;
    }
}
