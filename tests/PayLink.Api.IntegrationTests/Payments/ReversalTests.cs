using System.Net;
using System.Net.Http.Json;
using PayLink.Api.IntegrationTests.Configuration;
using PayLink.Api.IntegrationTests.Infrastructure;
using PayLink.Api.IntegrationTests.Reporting;
using PayLink.Modules.Payments.Domain;

namespace PayLink.Api.IntegrationTests.Payments;

/// <summary>
/// US-9.03 (FR-27, D-05, D-11): a customer asks for a Reversal of a Completed payment and support approves or
/// rejects it. An approved Reversal credits amount + fee (reversal.include_fee) from a PayLink account, claws
/// back an agent's commission, calls no biller, and leaves the payment Completed. Every step is audited.
/// </summary>
[Collection(MySqlCollection.Name)]
public sealed class ReversalTests(MySqlApiFactory factory)
{
    [Fact]
    public async Task An_approved_Reversal_credits_amount_and_fee_and_the_payment_stays_Completed()
    {
        // AC1.
        var (sara, saraClient) = await factory.NewCustomerWithAsync(500m);
        var paid = await saraClient.PayExpectingAsync((await saraClient.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        var admin = await factory.LoginAsAdminAsync();
        var totalsBefore = await admin.DailyTotalsAsync();

        var requested = await saraClient.RequestReversalAsync(paid.PaymentId, "Paid the wrong meter");
        Assert.Equal(("REQUESTED", 352.50m, paid.Reference), (requested.Status, requested.Amount, requested.PaymentReference));
        Assert.Equal(147.50m, (await saraClient.BalanceAsync()).Available); // Nothing moves before support decides.

        var support = await factory.LoginAsSupportAsync();
        Assert.Contains(await support.PendingReversalsAsync(), r => r.ReversalId == requested.ReversalId);
        var approved = await support.ApproveReversalAsync(requested.ReversalId);

        Assert.Equal("APPROVED", approved.Status);
        Assert.NotNull(approved.DecidedBy);
        Assert.Equal(500.00m, (await saraClient.BalanceAsync()).Available);
        Assert.Equal(PaymentStatus.Completed, (await saraClient.GetPaymentAsync(paid.PaymentId)).Status);
        Assert.DoesNotContain(await support.PendingReversalsAsync(), r => r.ReversalId == requested.ReversalId);

        var found = await support.SearchPaymentAsync(paid.Reference);
        Assert.Contains(found.LedgerEntries, e => e.Type == "REVERSAL" && e.WalletOwnerId == sara.Id && e.Amount == 352.50m);

        var audit = await admin.GetFromJsonAsync<List<AuditView>>("/api/accounts/audit?take=50", TestApi.Json);
        Assert.Contains(audit!, a => a.Action == "REVERSAL_REQUESTED" && a.ActorId == sara.Id);
        Assert.Contains(audit!, a => a.Action == "REVERSAL_APPROVED" && a.Details!.Contains(paid.Reference, StringComparison.Ordinal));

        // D-39: the daily totals show the Reversal on its own line; net = gross - Reversals.
        var totalsAfter = await admin.DailyTotalsAsync();
        Assert.Equal(352.50m, totalsAfter.Reversals - totalsBefore.Reversals);
        Assert.Equal(-352.50m, totalsAfter.NetValue - totalsBefore.NetValue);
        Assert.Equal(0m, totalsAfter.Value - totalsBefore.Value);
    }

    [Fact]
    public async Task Approving_the_Reversal_of_an_agent_payment_claws_back_the_commission()
    {
        // AC2: agent 1,000.00 - 352.50 + 1.00 = 648.50, then the 1.00 commission goes back: 647.50.
        var (agent, agentClient) = await factory.NewAgentWithAsync(1_000m);
        var (sara, saraClient) = await factory.NewCustomerAsync();
        var paid = await agentClient.PayExpectingAsync((await agentClient.QuoteForCustomerAsync(sara.Phone)).QuoteId, HttpStatusCode.OK);
        var admin = await factory.LoginAsAdminAsync();
        var totalsBefore = await admin.DailyTotalsAsync();

        var requested = await saraClient.RequestReversalAsync(paid.PaymentId, "The agent paid the wrong meter");
        var support = await factory.LoginAsSupportAsync();
        await support.ApproveReversalAsync(requested.ReversalId);

        Assert.Equal(352.50m, (await saraClient.BalanceAsync()).Available); // The customer whose bill it was gets the money.
        Assert.Equal(647.50m, (await agentClient.BalanceAsync()).Available);
        var found = await support.SearchPaymentAsync(paid.Reference);
        Assert.Contains(found.LedgerEntries, e => e.Type == "COMMISSION_REVERSAL" && e.WalletOwnerId == agent.Id && e.Amount == -1.00m);
        var totalsAfter = await admin.DailyTotalsAsync();
        Assert.Equal(1.00m, totalsAfter.CommissionClawbacks - totalsBefore.CommissionClawbacks);
    }

    [Fact]
    public async Task A_rejected_Reversal_moves_no_money_and_cannot_be_approved_later()
    {
        // AC3.
        var (_, saraClient) = await factory.NewCustomerWithAsync(500m);
        var paid = await saraClient.PayExpectingAsync((await saraClient.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        var requested = await saraClient.RequestReversalAsync(paid.PaymentId, "Changed my mind");
        var support = await factory.LoginAsSupportAsync();

        var rejected = await support.PostAsJsonAsync($"/api/reversals/{requested.ReversalId}/reject", new { reason = "The bill was correct" });
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        var view = (await rejected.Content.ReadFromJsonAsync<ReversalView>(TestApi.Json))!;

        Assert.Equal(("REJECTED", "The bill was correct"), (view.Status, view.DecisionNote));
        Assert.Equal(147.50m, (await saraClient.BalanceAsync()).Available);
        await (await support.PostAsync($"/api/reversals/{requested.ReversalId}/approve", null))
            .ShouldFailWithAsync(HttpStatusCode.Conflict, "REVERSAL_NOT_PENDING");
        Assert.Equal(147.50m, (await saraClient.BalanceAsync()).Available);
    }

    [Fact]
    public async Task Only_a_Completed_payment_without_a_Reversal_can_be_reversed()
    {
        // AC4.
        var (_, saraClient) = await factory.NewCustomerWithAsync(1_000m);
        var refunded = await saraClient.PayExpectingAsync((await saraClient.QuoteWaterAsync("0123456201")).QuoteId, HttpStatusCode.UnprocessableEntity);
        await (await saraClient.RequestReversalResponseAsync(refunded.PaymentId, "Please"))
            .ShouldFailWithAsync(HttpStatusCode.UnprocessableEntity, "REVERSAL_NOT_ALLOWED");

        var paid = await saraClient.PayExpectingAsync((await saraClient.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        await saraClient.RequestReversalAsync(paid.PaymentId, "Wrong meter");
        await (await saraClient.RequestReversalResponseAsync(paid.PaymentId, "Wrong meter, again"))
            .ShouldFailWithAsync(HttpStatusCode.Conflict, "REVERSAL_ALREADY_EXISTS");
    }

    [Fact]
    public async Task A_request_needs_a_reason_and_only_the_customer_asks_and_only_support_decides()
    {
        var (_, saraClient) = await factory.NewCustomerWithAsync(500m);
        var paid = await saraClient.PayExpectingAsync((await saraClient.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        var (_, omarClient) = await factory.NewCustomerAsync("Omar");

        await (await saraClient.RequestReversalResponseAsync(paid.PaymentId, " "))
            .ShouldFailWithAsync(HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await (await omarClient.RequestReversalResponseAsync(paid.PaymentId, "Not mine"))
            .ShouldFailWithAsync(HttpStatusCode.Forbidden, "FORBIDDEN");

        var requested = await saraClient.RequestReversalAsync(paid.PaymentId, "Wrong meter");
        await (await saraClient.PostAsync($"/api/reversals/{requested.ReversalId}/approve", null))
            .ShouldFailWithAsync(HttpStatusCode.Forbidden, "FORBIDDEN");
        await (await (await factory.LoginAsSupportAsync()).PostAsync($"/api/reversals/{Guid.NewGuid()}/approve", null))
            .ShouldFailWithAsync(HttpStatusCode.NotFound, "REVERSAL_NOT_FOUND");
    }
}

public sealed record ReversalView(
    Guid ReversalId,
    Guid PaymentId,
    string PaymentReference,
    Guid CustomerId,
    string Status,
    decimal Amount,
    string Reason,
    DateTimeOffset RequestedAt,
    Guid? DecidedBy,
    DateTimeOffset? DecidedAt,
    string? DecisionNote);

public static class ReversalsApi
{
    public static Task<HttpResponseMessage> RequestReversalResponseAsync(this HttpClient customer, Guid paymentId, string reason) =>
        customer.PostAsJsonAsync($"/api/payments/{paymentId}/reversal", new { reason });

    public static async Task<ReversalView> RequestReversalAsync(this HttpClient customer, Guid paymentId, string reason)
    {
        var response = await customer.RequestReversalResponseAsync(paymentId, reason);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ReversalView>(TestApi.Json))!;
    }

    public static async Task<ReversalView> ApproveReversalAsync(this HttpClient support, Guid reversalId)
    {
        ArgumentNullException.ThrowIfNull(support);
        var response = await support.PostAsync($"/api/reversals/{reversalId}/approve", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ReversalView>(TestApi.Json))!;
    }

    public static async Task<List<ReversalView>> PendingReversalsAsync(this HttpClient support)
    {
        ArgumentNullException.ThrowIfNull(support);
        return (await support.GetFromJsonAsync<List<ReversalView>>("/api/reversals?status=REQUESTED", TestApi.Json))!;
    }
}
