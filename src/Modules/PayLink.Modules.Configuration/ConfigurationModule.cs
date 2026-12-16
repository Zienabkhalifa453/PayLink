using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Modules.Configuration.Api;
using PayLink.Modules.Configuration.Application;
using PayLink.Modules.Configuration.Infrastructure;
using PayLink.SharedKernel.Modules;

namespace PayLink.Modules.Configuration;

/// <summary>
/// Configuration module (E11).
/// Responsibility: fee and limit values that admins change while the API runs (US-11.01, FR-24), with versions.
/// Its values are a configuration source of their own, so the other modules keep reading plain options and
/// never reference this module.
/// </summary>
public sealed class ConfigurationModule : IModule
{
    public string Name => "configuration";

    public string DisplayName => "Configuration";

    public IServiceCollection AddModule(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ConfigurationOptions>().Bind(configuration.GetSection(ConfigurationOptions.SectionName));

        // Last configuration source: an admin's value wins over appsettings.json and the environment.
        var overrides = new SettingOverrides();
        if (configuration is IConfigurationBuilder builder)
        {
            builder.Add(overrides);
        }

        services.AddSingleton(overrides);

        // The connection string is read when the first DbContext is created, so tests can replace it.
        services.AddDbContext<ConfigurationDbContext>((provider, options) => ConfigurationDbContext.Configure(
            options,
            provider.GetRequiredService<IConfiguration>().GetConnectionString("PayLink")
                ?? throw new InvalidOperationException("ConnectionStrings:PayLink is not set.")));

        services.AddScoped<SettingsReloader>();
        services.AddScoped<SettingsService>();
        services.AddHostedService<ConfigurationStartup>();
        return services;
    }

    public IEndpointRouteBuilder MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapConfigurationEndpoints(DisplayName);
}
