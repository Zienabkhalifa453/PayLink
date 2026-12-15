using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Billers;
using PayLink.Modules.BillerIntegration.Adapters;
using PayLink.Modules.BillerIntegration.Api;
using PayLink.Modules.BillerIntegration.Application;
using PayLink.SharedKernel.Modules;

namespace PayLink.Modules.BillerIntegration;

/// <summary>
/// Biller Integration module.
/// Responsibility: one adapter per biller hiding its protocol; timeout, retry and callback handling.
/// It keeps no data of its own: answers go to Payments through <see cref="IBillerResultSink"/>.
/// </summary>
public sealed class BillerIntegrationModule : IModule
{
    public string Name => "biller-integration";

    public string DisplayName => "Biller Integration";

    public IServiceCollection AddModule(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<BillersOptions>().Bind(configuration.GetSection(BillersOptions.SectionName));
        services.AddOptions<ElectroCoOptions>()
            .Bind(configuration.GetSection(ElectroCoOptions.SectionName))
            .Validate(o => o.ApiVersion is "v1" or "v2", "Billers:ElectroCo:ApiVersion must be v1 or v2.")
            .Validate(o => !o.UsesV2 || o.SigningKey.Length >= 16, "Billers:ElectroCo:SigningKey must have at least 16 characters when ApiVersion is v2.")
            .ValidateOnStart();
        services.AddOptions<AquaCoOptions>().Bind(configuration.GetSection(AquaCoOptions.SectionName));
        services.AddOptions<TopUpNetOptions>()
            .Bind(configuration.GetSection(TopUpNetOptions.SectionName))
            .Validate(o => o.CallbackSecret.Length >= 16, "Billers:TopUpNet:CallbackSecret must have at least 16 characters.")
            .ValidateOnStart();

        services.AddHttpClient(BillerHttp.ClientName, (provider, client) =>
        {
            client.BaseAddress = new Uri(provider.GetRequiredService<IOptions<BillersOptions>>().Value.MockBaseUrl.TrimEnd('/') + "/");

            // Timeouts are the gateway's job (live timeout, then the late-answer wait).
            client.Timeout = Timeout.InfiniteTimeSpan;
        });

        // One adapter per biller. A new biller = a new adapter here plus its configuration (hard case #8).
        services.AddSingleton<IBillerAdapter, ElectroCoAdapter>();
        services.AddSingleton<IBillerAdapter, AquaCoAdapter>();
        services.AddSingleton<TopUpNetAdapter>();
        services.AddSingleton<IBillerAdapter>(provider => provider.GetRequiredService<TopUpNetAdapter>());
        services.AddSingleton<IBillerCallbackReader>(provider => provider.GetRequiredService<TopUpNetAdapter>());

        services.AddSingleton<IBillerGateway, BillerGateway>();
        return services;
    }

    public IEndpointRouteBuilder MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapCallbackEndpoints(DisplayName);
}
