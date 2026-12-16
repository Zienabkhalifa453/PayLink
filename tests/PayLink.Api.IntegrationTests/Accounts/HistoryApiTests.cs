using System.Net;
using System.Net.Http.Json;
using PayLink.Api.IntegrationTests.Infrastructure;

namespace PayLink.Api.IntegrationTests.Accounts;

/// <summary>US-1.04 (FR-3, D-34): a customer's payments and top-ups in one list, newest first.</summary>
[Collection(MySqlCollection.Name)]
public sealed class HistoryApiTests(MySqlApiFactory factory)
{
    [Fact]
    public async Task History_shows_payments_and_top_ups_newest_first()
    {
        // AC1: a Completed payment of 352.50 and a top-up of 1,000.00.
        var (_, sara) = await factory.NewCustomerWithAsync(1_000m);
        var paid = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);

        var history = await sara.HistoryAsync();

        Assert.Equal(["PAYMENT", "TOP_UP"], history.Select(h => h.Type));
        var payment = history[0];
        Assert.Equal(
            (paid.Reference, paid.PaymentId, "electroco", 350.00m, 2.50m, 352.50m, "Completed"),
            (payment.Reference, payment.PaymentId, payment.BillerCode, payment.Amount, payment.Fee, payment.Total, payment.Status));
        var topUp = history[1];
        Assert.StartsWith("TU-", topUp.Reference, StringComparison.Ordinal);
        Assert.Equal((1_000m, 0m, 1_000m, "Completed"), (topUp.Amount, topUp.Fee, topUp.Total, topUp.Status));
        Assert.True(payment.At >= topUp.At);
    }

    [Fact]
    public async Task A_rejected_payment_shows_with_its_reason()
    {
        // AC2 (D-34): Rejected with INSUFFICIENT_FUNDS.
        var (_, sara) = await factory.NewCustomerWithAsync(100m);
        var rejected = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.UnprocessableEntity);

        var payment = Assert.Single(await sara.HistoryAsync(), h => h.Type == "PAYMENT");

        Assert.Equal((rejected.Reference, "Rejected", "INSUFFICIENT_FUNDS"), (payment.Reference, payment.Status, payment.FailureCode));
        Assert.False(string.IsNullOrWhiteSpace(payment.FailureReason));
    }

    [Fact]
    public async Task No_transactions_is_an_empty_list()
    {
        // AC3.
        var (_, sara) = await factory.NewCustomerAsync();

        Assert.Empty(await sara.HistoryAsync());
    }

    [Fact]
    public async Task Another_customers_history_is_forbidden_but_support_can_read_it()
    {
        // AC4; support reads it to answer complaints (FR-20).
        var (omar, _) = await factory.NewCustomerWithAsync(50m);
        var (_, sara) = await factory.NewCustomerAsync();

        var response = await sara.GetAsync(new Uri($"/api/accounts/{omar.Id}/history", UriKind.Relative));

        await response.ShouldFailWithAsync(HttpStatusCode.Forbidden, "FORBIDDEN");
        var support = await factory.LoginAsSupportAsync();
        Assert.Single(await support.HistoryAsync(omar.Id));
    }
}

/// <param name="Type">PAYMENT or TOP_UP.</param>
public sealed record HistoryItemView(
    string Type,
    string Reference,
    Guid? PaymentId,
    string? BillerCode,
    decimal Amount,
    decimal Fee,
    decimal Total,
    string Status,
    string? FailureCode,
    string? FailureReason,
    DateTimeOffset At);

public static class HistoryApi
{
    /// <summary>GET /api/accounts/me/history, or a given user's history.</summary>
    public static async Task<List<HistoryItemView>> HistoryAsync(this HttpClient client, Guid? userId = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        var response = await client.GetAsync(new Uri($"/api/accounts/{userId?.ToString() ?? "me"}/history", UriKind.Relative));
        await response.ShouldBeAsync(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<List<HistoryItemView>>(TestApi.Json))!;
    }
}
