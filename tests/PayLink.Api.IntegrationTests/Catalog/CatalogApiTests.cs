using System.Net;
using System.Net.Http.Json;
using PayLink.Api.IntegrationTests.Infrastructure;
using PayLink.Modules.Accounts.Application;
using PayLink.Modules.Catalog.Application;
using PayLink.Modules.Payments.Domain;

namespace PayLink.Api.IntegrationTests.Catalog;

/// <summary>The Biller Catalog through the API (E2: US-2.01, US-2.02, US-2.03) and new billers (US-5.04).</summary>
[Collection(MySqlCollection.Name)]
public sealed class CatalogApiTests(MySqlApiFactory factory)
{
    [Fact]
    public async Task Customers_see_each_biller_with_the_field_it_needs()
    {
        // US-2.03 AC1.
        var (_, sara) = await factory.NewCustomerAsync();

        var billers = await sara.GetFromJsonAsync<List<BillerView>>("/api/catalog/billers", TestApi.Json);

        Assert.Equal("meterNumber", Field(billers!, "electroco"));
        Assert.Equal("accountNumber", Field(billers!, "aquaco"));
        Assert.Equal("phoneNumber", Field(billers!, "topupnet"));
    }

    [Fact]
    public async Task An_unknown_service_is_SERVICE_NOT_FOUND()
    {
        // US-2.03 AC3.
        var (_, sara) = await factory.NewCustomerAsync();

        var response = await sara.GetAsync(new Uri($"/api/catalog/services/{Guid.NewGuid()}", UriKind.Relative));

        await response.ShouldFailWithAsync(HttpStatusCode.NotFound, "SERVICE_NOT_FOUND");
    }

    [Fact]
    public async Task A_new_biller_with_an_integration_can_be_quoted_and_paid()
    {
        // Hard case #8 (US-5.04 AC1) and US-2.01 AC1: an adapter plus catalog configuration, nothing else.
        var service = await factory.EnsureTestBillerAsync(TestBillerAdapter.NetLink);
        var (_, sara) = await factory.NewCustomerWithAsync(100m);

        var billers = await sara.GetFromJsonAsync<List<BillerView>>("/api/catalog/billers", TestApi.Json);
        Assert.Contains(billers!, b => b.Code == TestBillerAdapter.NetLink);

        var quote = await sara.QuoteAsync(service.Id, new { subscriberNumber = "007500" });
        Assert.Equal((75.00m, 2.00m, 77.00m), (quote.Amount, quote.Fee, quote.Total)); // Internet: 2.00 up to 200.00.

        var paid = await sara.PayExpectingAsync(quote.QuoteId, HttpStatusCode.OK);
        Assert.Equal(PaymentStatus.Completed, paid.Status);
        Assert.Equal((23.00m, 0m), Balance(await sara.BalanceAsync()));
    }

    [Fact]
    public async Task Adding_a_biller_is_audited()
    {
        // US-2.01 AC1: "an audit record is written".
        var admin = await factory.LoginAsAdminAsync();
        var added = await admin.PostAsJsonAsync("/api/catalog/billers", PaymentsApi.TestBiller("auditco", enabled: false));
        await added.ShouldBeAsync(HttpStatusCode.Created);
        var biller = await added.ReadAsync<BillerView>();

        var audit = await admin.GetFromJsonAsync<List<AuditLine>>($"/api/accounts/audit?subjectId={biller.Id}", TestApi.Json);

        Assert.Equal("BILLER_ADDED", Assert.Single(audit!).Action);
    }

    [Theory]
    [InlineData(2.00, 10_000.00)]
    [InlineData(5.00, 12_000.00)]
    public async Task A_range_outside_the_global_range_is_RANGE_OUTSIDE_GLOBAL(decimal min, decimal max)
    {
        // US-2.01 AC2, D-02: a service range can only narrow 5.00 to 10,000.00.
        var admin = await factory.LoginAsAdminAsync();

        var response = await admin.PostAsJsonAsync("/api/catalog/billers", PaymentsApi.TestBiller("rangeco", enabled: false, min: min, max: max));

        await response.ShouldFailWithAsync(HttpStatusCode.UnprocessableEntity, "RANGE_OUTSIDE_GLOBAL");
    }

    [Fact]
    public async Task Adding_an_existing_biller_is_BILLER_ALREADY_EXISTS()
    {
        // US-2.01 AC3: AquaCo is in the catalog from the start.
        var admin = await factory.LoginAsAdminAsync();

        var response = await admin.PostAsJsonAsync("/api/catalog/billers", PaymentsApi.TestBiller("aquaco"));

        await response.ShouldFailWithAsync(HttpStatusCode.Conflict, "BILLER_ALREADY_EXISTS");
    }

    [Fact]
    public async Task A_biller_without_an_integration_cannot_be_enabled()
    {
        // US-5.04 AC2: it may be in the catalog, but only disabled.
        var admin = await factory.LoginAsAdminAsync();

        var enabled = await admin.PostAsJsonAsync("/api/catalog/billers", PaymentsApi.TestBiller("ghostco"));
        await enabled.ShouldFailWithAsync(HttpStatusCode.UnprocessableEntity, "BILLER_INTEGRATION_MISSING");

        var disabled = await admin.PostAsJsonAsync("/api/catalog/billers", PaymentsApi.TestBiller("ghostco", enabled: false));
        await disabled.ShouldBeAsync(HttpStatusCode.Created);

        var enabling = await admin.PatchAsJsonAsync("/api/catalog/billers/ghostco", new { enabled = true, reason = "Go live" });
        await enabling.ShouldFailWithAsync(HttpStatusCode.UnprocessableEntity, "BILLER_INTEGRATION_MISSING");
    }

    [Fact]
    public async Task A_customer_cannot_disable_a_biller()
    {
        // US-2.02 AC4.
        var (_, sara) = await factory.NewCustomerAsync();

        var response = await sara.PatchAsJsonAsync("/api/catalog/billers/electroco", new { enabled = false });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task A_disabled_biller_disappears_and_its_quotes_can_no_longer_be_paid()
    {
        // US-2.02 AC1 and US-4.01 AC4: the Quote was made while the biller was enabled.
        var service = await factory.EnsureTestBillerAsync(TestBillerAdapter.QuietCo);
        var admin = await factory.LoginAsAdminAsync();
        var (_, sara) = await factory.NewCustomerWithAsync(100m);
        var quote = await sara.QuoteAsync(service.Id, new { subscriberNumber = "007500" });

        await (await admin.PatchAsJsonAsync($"/api/catalog/billers/{TestBillerAdapter.QuietCo}", new { enabled = false, reason = "Biller is down" }))
            .ShouldBeAsync(HttpStatusCode.OK);

        var paid = await sara.PayExpectingAsync(quote.QuoteId, HttpStatusCode.UnprocessableEntity);
        Assert.Equal(("BILLER_DISABLED", PaymentStatus.Rejected), (paid.Code, paid.Status));
        Assert.Equal((100m, 0m), Balance(await sara.BalanceAsync())); // No hold was made.

        var billers = await sara.GetFromJsonAsync<List<BillerView>>("/api/catalog/billers", TestApi.Json);
        Assert.DoesNotContain(billers!, b => b.Code == TestBillerAdapter.QuietCo);
        var newQuote = await sara.RequestQuoteAsync(service.Id, new { subscriberNumber = "007500" });
        await newQuote.ShouldFailWithAsync(HttpStatusCode.UnprocessableEntity, "BILLER_DISABLED");
    }

    [Fact]
    public async Task A_lower_maximum_applies_to_new_quotes_only()
    {
        // US-2.02 AC3: the Quote keeps the range it was made with.
        var service = await factory.EnsureTestBillerAsync(TestBillerAdapter.NetLink);
        var admin = await factory.LoginAsAdminAsync();
        var (_, sara) = await factory.NewCustomerWithAsync(2_000m);
        var oldQuote = await sara.QuoteAsync(service.Id, new { subscriberNumber = "050000" }); // 500.00

        await (await admin.PatchAsJsonAsync($"/api/catalog/services/{service.Id}", new { maxAmount = 300.00m })).ShouldBeAsync(HttpStatusCode.OK);
        try
        {
            var newQuote = await sara.QuoteAsync(service.Id, new { subscriberNumber = "050000" });

            Assert.Equal(PaymentStatus.Completed, (await sara.PayExpectingAsync(oldQuote.QuoteId, HttpStatusCode.OK)).Status);
            var refused = await sara.PayExpectingAsync(newQuote.QuoteId, HttpStatusCode.UnprocessableEntity);
            Assert.Equal("AMOUNT_ABOVE_MAX", refused.Code);
        }
        finally
        {
            await admin.PatchAsJsonAsync($"/api/catalog/services/{service.Id}", new { maxAmount = 10_000.00m });
        }
    }

    private static string Field(List<BillerView> billers, string code) =>
        billers.Single(b => b.Code == code).Services.Single().Fields.Single().Key;

    private static (decimal Available, decimal Held) Balance(WalletBalance balance) => (balance.Available, balance.Held);
}
