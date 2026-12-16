using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Notifications;
using PayLink.Contracts.Payments;
using PayLink.Modules.Notifications.Api;
using PayLink.Modules.Notifications.Application;
using PayLink.Modules.Notifications.Infrastructure;
using PayLink.SharedKernel.Messaging;
using PayLink.SharedKernel.Modules;

namespace PayLink.Modules.Notifications;

/// <summary>
/// Notifications module.
/// Responsibility: SMS and push messages after a payment's final result, with retries (US-8.01, US-8.02).
/// </summary>
public sealed class NotificationsModule : IModule
{
    public string Name => "notifications";

    public string DisplayName => "Notifications";

    public IServiceCollection AddModule(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<NotificationsOptions>()
            .Bind(configuration.GetSection(NotificationsOptions.SectionName))
            .Validate(o => o.MaxRetries >= 0 && o.BackoffBaseSeconds > 0, "Notifications:MaxRetries must be 0 or more and BackoffBaseSeconds more than 0.")
            .ValidateOnStart();

        // The connection string is read when the first DbContext is created, so tests can replace it.
        services.AddDbContext<NotificationsDbContext>((provider, options) => NotificationsDbContext.Configure(
            options,
            provider.GetRequiredService<IConfiguration>().GetConnectionString("PayLink")
                ?? throw new InvalidOperationException("ConnectionStrings:PayLink is not set.")));

        services.AddHttpClient(HttpNotificationProvider.ClientName, (provider, client) =>
        {
            client.BaseAddress = new Uri(provider.GetRequiredService<IOptions<NotificationsOptions>>().Value.ProviderBaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(10);
        });
        services.AddScoped<INotificationProvider, HttpNotificationProvider>();
        services.AddScoped<NotificationSender>();
        services.AddScoped<INotificationLog, NotificationLog>();
        services.AddScoped(provider => new NotificationRetryService(
            provider.GetRequiredService<NotificationsDbContext>(), provider.GetRequiredService<NotificationSender>()));

        services.AddIntegrationEventHandler<PaymentCompleted, PaymentNotificationHandler>();
        services.AddIntegrationEventHandler<PaymentFailed, PaymentNotificationHandler>();

        services.AddHostedService<NotificationsDatabaseInitializer>();
        services.AddHostedService<NotificationRetryWorker>();
        return services;
    }

    public IEndpointRouteBuilder MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapNotificationEndpoints(DisplayName);
}
