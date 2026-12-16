using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Audit;
using PayLink.Modules.Accounts.Api;
using PayLink.Modules.Accounts.Application;
using PayLink.Modules.Accounts.Infrastructure;
using PayLink.SharedKernel.Modules;

namespace PayLink.Modules.Accounts;

/// <summary>
/// Accounts and Wallet module.
/// Responsibility: customers, agents and staff (roles, login, verification, blocks), wallets with
/// available and held balances computed from an append-only ledger, top-ups, and the audit trail.
/// </summary>
public sealed class AccountsModule : IModule
{
    public string Name => "accounts";

    public string DisplayName => "Accounts and Wallet";

    public IServiceCollection AddModule(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AccountsOptions>().Bind(configuration.GetSection(AccountsOptions.SectionName));

        // The connection string is read when the first DbContext is created, so tests can replace it.
        services.AddDbContext<AccountsDbContext>((provider, options) => AccountsDbContext.Configure(
            options,
            provider.GetRequiredService<IConfiguration>().GetConnectionString("PayLink")
                ?? throw new InvalidOperationException("ConnectionStrings:PayLink is not set.")));

        services.AddScoped<AccountService>();
        services.AddScoped<WalletService>();
        services.AddScoped<HistoryService>();

        // What other modules may use, through PayLink.Contracts.
        services.AddScoped<IAccountDirectory, AccountDirectory>();
        services.AddScoped<IWalletLedger, WalletLedger>();
        services.AddScoped<ILedgerQueries, LedgerQueries>();
        services.AddScoped<IAuditTrail, AuditTrail>();

        services.AddHostedService<AccountsDatabaseInitializer>();
        return services;
    }

    public IEndpointRouteBuilder MapEndpoints(IEndpointRouteBuilder endpoints) =>
        endpoints.MapAccountEndpoints(DisplayName);
}
