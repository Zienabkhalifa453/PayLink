using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using PayLink.Api.IntegrationTests.Infrastructure;
using PayLink.Contracts.Accounts;
using PayLink.Modules.Accounts.Infrastructure;

namespace PayLink.Api.IntegrationTests.Accounts;

/// <summary>
/// The wallet side of a payment through <see cref="IWalletLedger"/> (what the Payments module will call),
/// against a real MySQL: hard case #4, safe retries, and the append-only ledger and audit trail.
/// </summary>
[Collection(MySqlCollection.Name)]
public sealed class WalletLedgerTests(MySqlApiFactory factory)
{
    [Fact]
    public async Task Concurrent_payments_never_overdraw_the_wallet()
    {
        // Hard case #4: 1,000.00 in the wallet, ten payments of 300.00 at the same moment.
        var (sara, client) = await factory.NewCustomerAsync();
        await (await client.CardTopUpAsync(1_000m)).ShouldBeAsync(HttpStatusCode.OK);

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(i =>
            WithLedgerAsync(ledger => ledger.HoldAsync(new FundsHold(Guid.NewGuid(), sara.Id, 300m, $"PL-RACE-{i}")))));

        Assert.Equal(3, results.Count(r => r.IsSuccess));
        Assert.All(results.Where(r => r.IsFailure), r => Assert.Equal("INSUFFICIENT_FUNDS", r.Error.Code));
        var balance = await client.BalanceAsync();
        Assert.Equal(100m, balance.Available);
        Assert.Equal(900m, balance.Held);
    }

    [Fact]
    public async Task Hold_then_release_gives_the_money_back_and_repeats_change_nothing()
    {
        var (sara, client) = await factory.NewCustomerAsync();
        await (await client.CardTopUpAsync(1_000m)).ShouldBeAsync(HttpStatusCode.OK);
        var payment = Guid.NewGuid();
        var hold = new FundsHold(payment, sara.Id, 352.50m, "PL-HOLD-1");

        Assert.True((await WithLedgerAsync(l => l.HoldAsync(hold))).IsSuccess);
        Assert.True((await WithLedgerAsync(l => l.HoldAsync(hold))).IsSuccess); // retry: no second hold
        Assert.Equal(647.50m, (await client.BalanceAsync()).Available);

        Assert.True((await WithLedgerAsync(l => l.ReleaseAsync(payment))).IsSuccess);
        Assert.True((await WithLedgerAsync(l => l.ReleaseAsync(payment))).IsSuccess); // duplicate failure result
        var balance = await client.BalanceAsync();
        Assert.Equal(1_000m, balance.Available);
        Assert.Equal(0m, balance.Held);

        var capture = await WithLedgerAsync(l => l.CaptureAsync(new PaymentCapture(payment, 350m, 2.50m, null, 0m, "PL-HOLD-1")));
        Assert.Equal("HOLD_ALREADY_RELEASED", capture.Error.Code);
    }

    [Fact]
    public async Task Capture_takes_the_held_money_and_pays_the_agent_commission()
    {
        // An agent pays Sara's 350.00 bill from the agent wallet (D-06) and earns 40% of the 2.50 fee (D-05).
        var (agent, agentClient) = await factory.NewAgentAsync();
        await (await agentClient.CardTopUpAsync(1_000m)).ShouldBeAsync(HttpStatusCode.OK);
        var payment = Guid.NewGuid();

        Assert.True((await WithLedgerAsync(l => l.HoldAsync(new FundsHold(payment, agent.Id, 352.50m, "PL-AGENT-1")))).IsSuccess);
        var captured = await WithLedgerAsync(l => l.CaptureAsync(new PaymentCapture(payment, 350m, 2.50m, agent.Id, 1.00m, "PL-AGENT-1")));
        Assert.True(captured.IsSuccess);
        Assert.True((await WithLedgerAsync(l => l.CaptureAsync(new PaymentCapture(payment, 350m, 2.50m, agent.Id, 1.00m, "PL-AGENT-1")))).IsSuccess);

        var balance = await agentClient.BalanceAsync();
        Assert.Equal(1_000m - 352.50m + 1.00m, balance.Available);
        Assert.Equal(0m, balance.Held);
    }

    [Fact]
    public async Task Hold_more_than_the_balance_is_refused()
    {
        var (sara, client) = await factory.NewCustomerAsync();
        await (await client.CardTopUpAsync(100m)).ShouldBeAsync(HttpStatusCode.OK);

        var result = await WithLedgerAsync(l => l.HoldAsync(new FundsHold(Guid.NewGuid(), sara.Id, 352.50m, "PL-POOR")));

        Assert.Equal("INSUFFICIENT_FUNDS", result.Error.Code);
        Assert.Equal(100m, (await client.BalanceAsync()).Available);
    }

    [Fact]
    public async Task Ledger_entries_cannot_be_changed_or_deleted()
    {
        var (_, client) = await factory.NewCustomerAsync();
        await (await client.CardTopUpAsync(100m)).ShouldBeAsync(HttpStatusCode.OK);

        var update = await Assert.ThrowsAsync<MySqlException>(
            () => ExecuteSqlAsync("UPDATE accounts_ledger_entries SET amount = amount * 10"));
        var delete = await Assert.ThrowsAsync<MySqlException>(
            () => ExecuteSqlAsync("DELETE FROM accounts_ledger_entries"));

        Assert.StartsWith("LEDGER_IMMUTABLE", update.Message, StringComparison.Ordinal);
        Assert.StartsWith("LEDGER_IMMUTABLE", delete.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("accounts_ledger_entries")]
    [InlineData("accounts_audit_records")]
    public async Task The_app_user_cannot_empty_the_ledger_or_the_audit_trail(string table)
    {
        // MySQL fires no trigger on TRUNCATE; the app user has no DROP privilege, which TRUNCATE needs.
        var truncate = await Assert.ThrowsAsync<MySqlException>(() => ExecuteSqlAsync($"TRUNCATE TABLE {table}"));

        Assert.Equal(MySqlErrorCode.TableAccessDenied, truncate.ErrorCode);
    }

    [Fact]
    public async Task Audit_records_cannot_be_changed_or_deleted()
    {
        var (sara, _) = await factory.NewCustomerAsync();
        var support = await factory.LoginAsSupportAsync();
        await (await support.PostAsync(
            new Uri($"/api/accounts/{sara.Id}/block", UriKind.Relative),
            System.Net.Http.Json.JsonContent.Create(new { reason = "test" }))).ShouldBeAsync(HttpStatusCode.OK);

        var update = await Assert.ThrowsAsync<MySqlException>(
            () => ExecuteSqlAsync("UPDATE accounts_audit_records SET reason = 'rewritten'"));
        var delete = await Assert.ThrowsAsync<MySqlException>(() => ExecuteSqlAsync("DELETE FROM accounts_audit_records"));

        Assert.StartsWith("AUDIT_IMMUTABLE", update.Message, StringComparison.Ordinal);
        Assert.StartsWith("AUDIT_IMMUTABLE", delete.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_whole_ledger_always_sums_to_zero()
    {
        var (_, client) = await factory.NewCustomerAsync();
        await (await client.CardTopUpAsync(250m)).ShouldBeAsync(HttpStatusCode.OK);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountsDbContext>();

        Assert.Equal(0m, await db.LedgerEntries.SumAsync(e => e.Amount));
    }

    private async Task<SharedKernel.Results.Result> WithLedgerAsync(Func<IWalletLedger, Task<SharedKernel.Results.Result>> action)
    {
        // A scope per call, like a request per payment: separate DbContexts and connections.
        await using var scope = factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IWalletLedger>());
    }

    private async Task ExecuteSqlAsync(string sql)
    {
        await using var connection = new MySqlConnection(factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new MySqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
