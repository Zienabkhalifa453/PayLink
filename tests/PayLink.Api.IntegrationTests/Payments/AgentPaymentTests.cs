using System.Net;
using System.Net.Http.Json;
using PayLink.Api.IntegrationTests.Accounts;
using PayLink.Api.IntegrationTests.Infrastructure;
using PayLink.Modules.Payments.Application;
using PayLink.Modules.Payments.Domain;

namespace PayLink.Api.IntegrationTests.Payments;

/// <summary>
/// US-7.01 (FR-17, D-05, D-06): an agent pays a registered customer's bill from the agent's wallet and earns
/// commission.rate × fee (0.40 × 2.50 = 1.00). Limits, velocity and blocks are the customer's.
/// </summary>
[Collection(MySqlCollection.Name)]
public sealed class AgentPaymentTests(MySqlApiFactory factory)
{
    [Fact]
    public async Task An_agent_pays_for_a_customer_from_the_agent_wallet_and_earns_commission()
    {
        // AC1: agent 1,000.00 - 352.50 + 1.00 = 648.50; Sara's wallet unchanged.
        var (agent, agentClient) = await factory.NewAgentWithAsync(1_000m);
        var (sara, saraClient) = await factory.NewCustomerAsync();

        var quote = await agentClient.QuoteForCustomerAsync(sara.Phone);
        var paid = await agentClient.PayExpectingAsync(quote.QuoteId, HttpStatusCode.OK);

        Assert.Equal((350.00m, 2.50m, 352.50m), (quote.Amount, quote.Fee, quote.Total));
        Assert.Equal(PaymentStatus.Completed, paid.Status);
        Assert.Equal(648.50m, (await agentClient.BalanceAsync()).Available);
        Assert.Equal(0m, (await saraClient.BalanceAsync()).Available);
        var payment = await saraClient.GetPaymentAsync(paid.PaymentId); // Sara sees the payment of her bill.
        Assert.Equal((sara.Id, agent.Id), (payment.CustomerId, payment.AgentId));
        Assert.Equal(paid.PaymentId, (await agentClient.GetPaymentAsync(paid.PaymentId)).PaymentId);

        var found = await (await factory.LoginAsSupportAsync()).SearchPaymentAsync(paid.Reference);
        Assert.Contains(found.LedgerEntries, e => e.Type == "COMMISSION" && e.WalletOwnerId == agent.Id && e.Amount == 1.00m);
        Assert.Contains(found.LedgerEntries, e => e.Type == "FEE_INCOME" && e.Amount == 2.50m);
        Assert.Equal(("AGENT", agent.Id), (found.Events[0].Actor, found.Events[0].ActorId));
        Assert.Contains(await saraClient.HistoryAsync(), h => h.Reference == paid.Reference);
        Assert.Contains(await agentClient.HistoryAsync(), h => h.Reference == paid.Reference);
    }

    [Fact]
    public async Task The_customers_daily_limit_applies_even_when_the_agent_has_funds()
    {
        // AC2, with a lower limit so the test needs one payment of Sara's own: 352.50 + 352.50 > 500.00.
        using var lowLimit = factory.UseSettings(new Dictionary<string, string?> { ["Fraud:DailyLimits:Basic"] = "500.00" });
        var (_, agentClient) = await factory.NewAgentWithAsync(1_000m);
        var (sara, saraClient) = await factory.NewCustomerWithAsync(400m);
        await saraClient.PayExpectingAsync((await saraClient.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);

        var refused = await agentClient.PayExpectingAsync(
            (await agentClient.QuoteForCustomerAsync(sara.Phone)).QuoteId, HttpStatusCode.UnprocessableEntity);

        Assert.Equal(("DAILY_LIMIT_EXCEEDED", PaymentStatus.Rejected), (refused.Code, refused.Status));
        Assert.Equal(1_000m, (await agentClient.BalanceAsync()).Available);
    }

    [Fact]
    public async Task An_agent_short_of_funds_is_refused()
    {
        // AC3: the agent wallet has 300.00.
        var (_, agentClient) = await factory.NewAgentWithAsync(300m);
        var (sara, _) = await factory.NewCustomerAsync();

        var refused = await agentClient.PayExpectingAsync(
            (await agentClient.QuoteForCustomerAsync(sara.Phone)).QuoteId, HttpStatusCode.UnprocessableEntity);

        Assert.Equal(("INSUFFICIENT_FUNDS", PaymentStatus.Rejected), (refused.Code, refused.Status));
    }

    [Fact]
    public async Task An_agent_cannot_pay_for_a_phone_that_is_not_a_registered_customer()
    {
        // AC3, D-06: registered customers only (another agent is not a customer either).
        var (_, agentClient) = await factory.NewAgentWithAsync(500m);
        var (otherAgent, _) = await factory.NewAgentAsync();

        await (await agentClient.RequestQuoteForCustomerAsync(TestApi.NewPhone()))
            .ShouldFailWithAsync(HttpStatusCode.NotFound, "CUSTOMER_NOT_FOUND");
        await (await agentClient.RequestQuoteForCustomerAsync(otherAgent.Phone))
            .ShouldFailWithAsync(HttpStatusCode.NotFound, "CUSTOMER_NOT_FOUND");
        await (await agentClient.RequestQuoteAsync(PaymentsApi.ElectroCo, new { meterNumber = PaymentsApi.Meter }))
            .ShouldFailWithAsync(HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task A_failed_agent_payment_returns_the_money_to_the_agent_and_pays_no_commission()
    {
        // AC4: meter ending 999 is refused by ElectroCo.
        var (_, agentClient) = await factory.NewAgentWithAsync(1_000m);
        var (sara, _) = await factory.NewCustomerAsync();

        var refused = await agentClient.PayExpectingAsync(
            (await agentClient.QuoteForCustomerAsync(sara.Phone, "01234567999")).QuoteId, HttpStatusCode.UnprocessableEntity);

        Assert.Equal(PaymentStatus.Refunded, refused.Status);
        Assert.Equal(1_000m, (await agentClient.BalanceAsync()).Available);
        var found = await (await factory.LoginAsSupportAsync()).SearchPaymentAsync(refused.Reference);
        Assert.DoesNotContain(found.LedgerEntries, e => e.Type == "COMMISSION");
    }

    [Fact]
    public async Task A_customer_cannot_see_an_agent_payment_for_someone_else()
    {
        var (_, agentClient) = await factory.NewAgentWithAsync(500m);
        var (sara, _) = await factory.NewCustomerAsync();
        var (_, omar) = await factory.NewCustomerAsync("Omar");
        var paid = await agentClient.PayExpectingAsync((await agentClient.QuoteForCustomerAsync(sara.Phone)).QuoteId, HttpStatusCode.OK);

        var response = await omar.GetAsync(new Uri($"/api/payments/{paid.PaymentId}", UriKind.Relative));

        await response.ShouldFailWithAsync(HttpStatusCode.Forbidden, "FORBIDDEN");
    }
}

public static class AgentPaymentsApi
{
    /// <summary>An agent with this much money in the wallet (card top-up).</summary>
    public static async Task<(PayLink.Modules.Accounts.Application.UserProfile Agent, HttpClient Client)> NewAgentWithAsync(
        this MySqlApiFactory factory, decimal balance)
    {
        var (agent, client) = await factory.NewAgentAsync();
        await (await client.CardTopUpAsync(balance)).ShouldBeAsync(HttpStatusCode.OK);
        return (agent, client);
    }

    public static Task<HttpResponseMessage> RequestQuoteForCustomerAsync(this HttpClient agent, string customerPhone, string meter = PaymentsApi.Meter) =>
        agent.PostAsJsonAsync("/api/payments/quotes", new { serviceId = PaymentsApi.ElectroCo, fields = new { meterNumber = meter }, customerPhone });

    /// <summary>An agent's Quote for a customer's electricity bill.</summary>
    public static async Task<QuoteView> QuoteForCustomerAsync(this HttpClient agent, string customerPhone, string meter = PaymentsApi.Meter)
    {
        var response = await agent.RequestQuoteForCustomerAsync(customerPhone, meter);
        await response.ShouldBeAsync(HttpStatusCode.Created);
        return await response.ReadAsync<QuoteView>();
    }
}
