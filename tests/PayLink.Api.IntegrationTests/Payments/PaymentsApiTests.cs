using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using PayLink.Api.IntegrationTests.Infrastructure;
using PayLink.Modules.Accounts.Application;
using PayLink.Modules.Payments.Domain;

namespace PayLink.Api.IntegrationTests.Payments;

/// <summary>Quotes and paying from the wallet (E3, E4), with the real fraud chain and wallet.</summary>
[Collection(MySqlCollection.Name)]
public sealed class PaymentsApiTests(MySqlApiFactory factory)
{
    [Fact]
    public async Task An_electricity_bill_is_quoted_and_paid_from_the_wallet()
    {
        // US-3.01 AC1, US-4.01 AC1, US-5.01 AC1.
        var (_, sara) = await factory.NewCustomerWithAsync(1_000m);

        var quote = await sara.QuoteElectricityAsync();
        Assert.Equal((350.00m, 2.50m, 352.50m), (quote.Amount, quote.Fee, quote.Total));
        Assert.InRange(quote.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(14), DateTimeOffset.UtcNow.AddMinutes(16));

        var response = await sara.PayAsync(quote.QuoteId);
        await response.ShouldBeAsync(HttpStatusCode.OK);
        var payment = await sara.GetPaymentAsync((await response.ReadOutcomeAsync()).PaymentId);

        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.StartsWith("PL-", payment.Reference, StringComparison.Ordinal);
        Assert.Equal(
            [PaymentStatus.Initiated, PaymentStatus.FundsHeld, PaymentStatus.SentToBiller, PaymentStatus.Completed],
            payment.History.Select(h => h.To));
        Assert.Equal((647.50m, 0m), Balance(await sara.BalanceAsync()));
    }

    [Fact]
    public async Task A_mobile_top_up_is_quoted_for_the_amount_the_customer_enters()
    {
        // US-3.01 AC2: no bill inquiry; the Quote shows the fee (1.5%).
        var (_, sara) = await factory.NewCustomerAsync();

        var quote = await sara.QuoteTopUpAsync(100.00m);

        Assert.Equal((100.00m, 1.50m, 101.50m), (quote.Amount, quote.Fee, quote.Total));
    }

    [Theory]
    [InlineData("123", HttpStatusCode.BadRequest, "INVALID_INPUT")]
    [InlineData("00000000000", HttpStatusCode.NotFound, "BILL_NOT_FOUND")]
    public async Task A_wrong_meter_number_gets_no_quote(string meter, HttpStatusCode status, string code)
    {
        // US-3.01 AC3: wrong format, or a meter ElectroCo doesn't know.
        var (_, sara) = await factory.NewCustomerAsync();

        var response = await sara.RequestQuoteAsync(PaymentsApi.ElectroCo, new { meterNumber = meter });

        await response.ShouldFailWithAsync(status, code);
    }

    [Fact]
    public async Task A_repeated_request_returns_the_first_payment_and_charges_once()
    {
        // Hard case #1 (US-4.02 AC1, AC3, AC4); keys belong to one customer (D-08).
        var (_, sara) = await factory.NewCustomerWithAsync(1_000m);
        var quote = await sara.QuoteElectricityAsync();
        var key = Guid.NewGuid().ToString();

        var first = await sara.PayExpectingAsync(quote.QuoteId, HttpStatusCode.OK, key);
        var repeat = await sara.PayExpectingAsync(quote.QuoteId, HttpStatusCode.OK, key);

        Assert.Equal((first.PaymentId, first.Reference, PaymentStatus.Completed), (repeat.PaymentId, repeat.Reference, repeat.Status));
        Assert.Equal((647.50m, 0m), Balance(await sara.BalanceAsync()));

        var otherQuote = await sara.QuoteElectricityAsync();
        await (await sara.PayAsync(otherQuote.QuoteId, key)).ShouldFailWithAsync(HttpStatusCode.Conflict, "IDEMPOTENCY_KEY_REUSED");
        var withoutKey = await sara.SendAsync(TestApi.WithKey(HttpMethod.Post, "/api/payments", new { otherQuote.QuoteId }, key: null));
        await withoutKey.ShouldFailWithAsync(HttpStatusCode.BadRequest, "IDEMPOTENCY_KEY_MISSING");

        var (_, omar) = await factory.NewCustomerWithAsync(1_000m);
        var omarsPayment = await omar.PayExpectingAsync((await omar.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK, key);
        Assert.NotEqual(first.PaymentId, omarsPayment.PaymentId);
    }

    [Fact]
    public async Task A_quote_pays_one_payment_only()
    {
        var (_, sara) = await factory.NewCustomerWithAsync(1_000m);
        var quote = await sara.QuoteElectricityAsync();
        await sara.PayExpectingAsync(quote.QuoteId, HttpStatusCode.OK);

        var again = await sara.PayAsync(quote.QuoteId); // A new key: a new request for the same Quote.

        await again.ShouldFailWithAsync(HttpStatusCode.Conflict, "QUOTE_ALREADY_USED");
        Assert.Equal(647.50m, (await sara.BalanceAsync()).Available);
    }

    [Fact]
    public async Task An_expired_quote_is_rejected_and_no_money_moves()
    {
        // US-4.01 AC2: older than quote.ttl_minutes.
        var (_, sara) = await factory.NewCustomerWithAsync(1_000m);
        var quote = await sara.QuoteElectricityAsync();
        await factory.WithPaymentsDbAsync(db => db.Quotes.Where(q => q.Id == quote.QuoteId)
            .ExecuteUpdateAsync(set => set.SetProperty(q => q.ExpiresAt, DateTimeOffset.UtcNow.AddSeconds(-1))));

        var rejected = await sara.PayExpectingAsync(quote.QuoteId, HttpStatusCode.UnprocessableEntity);

        Assert.Equal(("QUOTE_EXPIRED", PaymentStatus.Rejected), (rejected.Code, rejected.Status));
        Assert.StartsWith("PL-", rejected.Reference, StringComparison.Ordinal); // D-34: rejected payments have a reference.
        Assert.Equal((1_000m, 0m), Balance(await sara.BalanceAsync()));
    }

    [Fact]
    public async Task Too_little_money_is_rejected_at_the_hold()
    {
        // US-4.01 AC3: 300.00 available, 352.50 to pay.
        var (_, sara) = await factory.NewCustomerWithAsync(300m);

        var rejected = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.UnprocessableEntity);

        Assert.Equal(("INSUFFICIENT_FUNDS", PaymentStatus.Rejected), (rejected.Code, rejected.Status));
        Assert.Equal((300m, 0m), Balance(await sara.BalanceAsync()));
    }

    [Fact]
    public async Task Two_payments_at_once_never_overdraw_the_wallet()
    {
        // Hard case #4 (US-4.07 AC1): 400.00 available, two payments of 352.50 at the same moment.
        var (_, sara) = await factory.NewCustomerWithAsync(400m);
        var quotes = new[] { await sara.QuoteElectricityAsync(), await sara.QuoteElectricityAsync() };

        var responses = await Task.WhenAll(quotes.Select(q => sara.PayAsync(q.QuoteId)));
        var outcomes = await Task.WhenAll(responses.Select(r => r.ReadOutcomeAsync()));

        Assert.Single(outcomes, o => o.Status == PaymentStatus.Completed);
        Assert.Single(outcomes, o => o is { Status: PaymentStatus.Rejected, Code: "INSUFFICIENT_FUNDS" });
        Assert.Equal((47.50m, 0m), Balance(await sara.BalanceAsync()));
    }

    [Fact]
    public async Task Two_payments_at_once_never_break_the_daily_limit()
    {
        // US-4.07 AC2: a basic account with 4,800.00 counted today (limit 5,000.00), then two payments of 152.50.
        var (_, sara) = await factory.NewCustomerWithAsync(10_000m);
        var big = await sara.QuoteTopUpAsync(4_729.06m);
        Assert.Equal(4_800.00m, big.Total); // 4,729.06 + 1.5% (70.94).
        await sara.PayExpectingAsync(big.QuoteId, HttpStatusCode.Accepted);

        var quotes = new[] { await sara.QuoteTopUpAsync(150.25m), await sara.QuoteTopUpAsync(150.25m) };
        Assert.All(quotes, q => Assert.Equal(152.50m, q.Total));
        var responses = await Task.WhenAll(quotes.Select(q => sara.PayAsync(q.QuoteId)));
        var outcomes = await Task.WhenAll(responses.Select(r => r.ReadOutcomeAsync()));

        Assert.Single(outcomes, o => o is { Status: PaymentStatus.Rejected, Code: "DAILY_LIMIT_EXCEEDED" });
        Assert.Single(outcomes, o => o.Status != PaymentStatus.Rejected);
    }

    [Fact]
    public async Task The_sixth_payment_in_a_minute_is_VELOCITY_BLOCKED()
    {
        // FR-19, D-14: at most 5 payments in 60 seconds.
        var (_, sara) = await factory.NewCustomerWithAsync(100m);
        var quotes = new List<Guid>();
        for (var i = 0; i < 6; i++)
        {
            quotes.Add((await sara.QuoteTopUpAsync(10.00m)).QuoteId);
        }

        foreach (var quote in quotes.Take(5))
        {
            await sara.PayExpectingAsync(quote, HttpStatusCode.Accepted);
        }

        var sixth = await sara.PayExpectingAsync(quotes[5], HttpStatusCode.UnprocessableEntity);
        Assert.Equal("VELOCITY_BLOCKED", sixth.Code);
    }

    [Fact]
    public async Task A_blocked_customer_cannot_pay()
    {
        // FR-21, D-18: the first rule of the fraud chain (D-37).
        var (customer, sara) = await factory.NewCustomerWithAsync(1_000m);
        var quote = await sara.QuoteElectricityAsync();
        var support = await factory.LoginAsSupportAsync();
        await (await support.PostAsJsonAsync($"/api/accounts/{customer.Id}/block", new { reason = "Suspicious activity" }))
            .ShouldBeAsync(HttpStatusCode.OK);

        var rejected = await sara.PayExpectingAsync(quote.QuoteId, HttpStatusCode.UnprocessableEntity);

        Assert.Equal("ACCOUNT_BLOCKED", rejected.Code);
        Assert.Equal((1_000m, 0m), Balance(await sara.BalanceAsync()));
    }

    [Fact]
    public async Task A_customer_cannot_read_another_customers_payment()
    {
        var (_, sara) = await factory.NewCustomerWithAsync(1_000m);
        var paid = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        var (_, omar) = await factory.NewCustomerAsync();
        var support = await factory.LoginAsSupportAsync();

        var asOmar = await omar.GetAsync(new Uri($"/api/payments/{paid.PaymentId}", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Forbidden, asOmar.StatusCode);
        Assert.Equal(PaymentStatus.Completed, (await support.GetPaymentAsync(paid.PaymentId)).Status);
    }

    private static (decimal Available, decimal Held) Balance(WalletBalance balance) => (balance.Available, balance.Held);
}
