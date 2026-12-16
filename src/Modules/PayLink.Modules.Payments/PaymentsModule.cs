using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Payments;
using PayLink.Modules.Payments.Api;
using PayLink.Modules.Payments.Application;
using PayLink.Modules.Payments.Infrastructure;
using PayLink.SharedKernel.Modules;

namespace PayLink.Modules.Payments;

/// <summary>
/// Payment Processing module.
/// Responsibility: payment life cycle (State), idempotency, orchestration of the pay-a-bill steps.
/// </summary>
public sealed class PaymentsModule : IModule
{
    public string Name => "payments";

    public string DisplayName => "Payment Processing";

    public IServiceCollection AddModule(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PaymentsOptions>().Bind(configuration.GetSection(PaymentsOptions.SectionName));

        // The connection string is read when the first DbContext is created, so tests can replace it.
        services.AddDbContext<PaymentsDbContext>((provider, options) => PaymentsDbContext.Configure(
            options,
            provider.GetRequiredService<IConfiguration>().GetConnectionString("PayLink")
                ?? throw new InvalidOperationException("ConnectionStrings:PayLink is not set.")));

        services.AddScoped<QuoteService>();
        services.AddScoped<PaymentService>();
        services.AddScoped<PaymentSearchService>();
        services.AddScoped<DailyTotalsService>();
        services.AddScoped<ReversalService>();
        services.AddScoped<BillerResultHandler>();
        services.AddScoped<PaymentFollowUpService>();
        services.AddSingleton<OutboxSignal>();
        services.AddScoped<OutboxSender>();
        services.AddScoped<IPaymentRecords, PaymentRecords>();

        // What other modules may use, through PayLink.Contracts: Biller Integration hands callbacks here.
        services.AddScoped<IBillerResultSink>(provider => provider.GetRequiredService<BillerResultHandler>());

        services.AddHostedService<PaymentsDatabaseInitializer>();
        services.AddHostedService<PaymentFollowUpWorker>();
        services.AddHostedService<OutboxRelay>();
        return services;
    }

    public IEndpointRouteBuilder MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapPaymentEndpoints(DisplayName);
}
