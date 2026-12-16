using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Modules.Accounts.Application;
using PayLink.Modules.Catalog.Application;
using PayLink.Modules.Catalog.Infrastructure;
using PayLink.Modules.Payments.Application;
using PayLink.Modules.Payments.Domain;
using PayLink.Modules.Payments.Infrastructure;

namespace PayLink.Api.IntegrationTests.Infrastructure;

/// <summary>Helpers for the catalog and payment tests, in the words of the user stories.</summary>
public static class PaymentsApi
{
    public static readonly Guid ElectroCo = SeedCatalog.ElectroCoServiceId;
    public static readonly Guid AquaCo = SeedCatalog.AquaCoServiceId;
    public static readonly Guid TopUpNet = SeedCatalog.TopUpNetServiceId;

    /// <summary>A meter the ElectroCo mock answers at once: 350.00 owed.</summary>
    public const string Meter = "01234567890";

    /// <summary>An account the AquaCo mock answers (after its delay): 200.00 owed.</summary>
    public const string WaterAccount = "0123456789";

    /// <summary>A phone the TopUpNet mock accepts and later confirms by callback.</summary>
    public const string Phone = "01012345678";

    public static Task<HttpResponseMessage> RequestQuoteAsync(this HttpClient client, Guid serviceId, object fields, decimal? amount = null) =>
        client.PostAsJsonAsync("/api/payments/quotes", new { serviceId, fields, amount });

    public static async Task<QuoteView> QuoteAsync(this HttpClient client, Guid serviceId, object fields, decimal? amount = null)
    {
        var response = await client.RequestQuoteAsync(serviceId, fields, amount);
        await response.ShouldBeAsync(HttpStatusCode.Created);
        return await response.ReadAsync<QuoteView>();
    }

    public static Task<QuoteView> QuoteElectricityAsync(this HttpClient client, string meter = Meter) =>
        client.QuoteAsync(ElectroCo, new { meterNumber = meter });

    public static Task<QuoteView> QuoteWaterAsync(this HttpClient client, string account = WaterAccount) =>
        client.QuoteAsync(AquaCo, new { accountNumber = account });

    public static Task<QuoteView> QuoteTopUpAsync(this HttpClient client, decimal amount, string phone = Phone) =>
        client.QuoteAsync(TopUpNet, new { phoneNumber = phone }, amount);

    public static Task<HttpResponseMessage> PayAsync(this HttpClient client, Guid quoteId, string? key = null) =>
        client.SendAsync(TestApi.WithKey(HttpMethod.Post, "/api/payments", new { quoteId }, key ?? Guid.NewGuid().ToString()));

    /// <summary>What any pay response says: 200 and 202 carry the payment, 422 a problem with the payment's id.</summary>
    public static async Task<PaymentOutcome> ReadOutcomeAsync(this HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        if (response.StatusCode == HttpStatusCode.UnprocessableEntity)
        {
            return new PaymentOutcome(
                response.StatusCode,
                root.GetProperty("paymentId").GetGuid(),
                root.GetProperty("reference").GetString()!,
                Enum.Parse<PaymentStatus>(root.GetProperty("paymentStatus").GetString()!),
                root.GetProperty("code").GetString());
        }

        var payment = root.Deserialize<PaymentView>(TestApi.Json)!;
        return new PaymentOutcome(response.StatusCode, payment.PaymentId, payment.Reference, payment.Status, payment.FailureCode);
    }

    /// <summary>Pays and checks the HTTP status: 200 Completed, 202 still waiting, 422 did not go through.</summary>
    public static async Task<PaymentOutcome> PayExpectingAsync(this HttpClient client, Guid quoteId, HttpStatusCode expected, string? key = null)
    {
        var response = await client.PayAsync(quoteId, key);
        await response.ShouldBeAsync(expected);
        return await response.ReadOutcomeAsync();
    }

    public static async Task<PaymentView> GetPaymentAsync(this HttpClient client, Guid paymentId)
    {
        var response = await client.GetAsync(new Uri($"/api/payments/{paymentId}", UriKind.Relative));
        await response.ShouldBeAsync(HttpStatusCode.OK);
        return await response.ReadAsync<PaymentView>();
    }

    /// <summary>Waits for an answer that arrives on its own (late reply, callback), up to <paramref name="seconds"/>.</summary>
    public static async Task<PaymentView> WaitForStatusAsync(this HttpClient client, Guid paymentId, PaymentStatus status, int seconds = 15)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(seconds);
        while (true)
        {
            var payment = await client.GetPaymentAsync(paymentId);
            if (payment.Status == status)
            {
                return payment;
            }

            if (DateTimeOffset.UtcNow > deadline)
            {
                Assert.Fail($"Payment {payment.Reference} is {payment.Status}, still not {status} after {seconds} s.");
            }

            await Task.Delay(200);
        }
    }

    /// <summary>Runs one follow-up round as if it were <paramref name="now"/>: overdue answers, due re-queries.</summary>
    public static async Task RunFollowUpsAsync(this MySqlApiFactory factory, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(factory);
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PaymentFollowUpService>().RunDueAsync(now);
    }

    /// <summary>Reads the Payments tables directly, for what the API does not show (answer log, follow-ups).</summary>
    public static async Task<T> WithPaymentsDbAsync<T>(this MySqlApiFactory factory, Func<PaymentsDbContext, Task<T>> query)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(query);
        await using var scope = factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<PaymentsDbContext>());
    }

    /// <summary>A customer with this much money in the wallet.</summary>
    public static async Task<(UserProfile Customer, HttpClient Client)> NewCustomerWithAsync(
        this MySqlApiFactory factory, decimal balance)
    {
        var (customer, client) = await factory.NewCustomerAsync();
        await (await client.CardTopUpAsync(balance)).ShouldBeAsync(HttpStatusCode.OK);
        return (customer, client);
    }

    /// <summary>
    /// Makes sure a test-only biller (see <see cref="TestBillerAdapter"/>) is in the catalog, enabled, with one
    /// "Home internet" service; returns that service. Safe to call from every test that needs it.
    /// </summary>
    public static async Task<ServiceView> EnsureTestBillerAsync(this MySqlApiFactory factory, string code)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var admin = await factory.LoginAsAdminAsync();
        var added = await admin.PostAsJsonAsync("/api/catalog/billers", TestBiller(code));
        if (added.StatusCode != HttpStatusCode.Created)
        {
            await added.ShouldFailWithAsync(HttpStatusCode.Conflict, "BILLER_ALREADY_EXISTS");
            await (await admin.PatchAsJsonAsync($"/api/catalog/billers/{code}", new { enabled = true })).ShouldBeAsync(HttpStatusCode.OK);
        }

        var billers = await admin.GetFromJsonAsync<List<BillerView>>("/api/catalog/billers?includeDisabled=true", TestApi.Json);
        return billers!.Single(b => b.Code == code).Services.Single();
    }

    public static object TestBiller(string code, bool? enabled = null, decimal min = 5.00m, decimal max = 10_000.00m) => new
    {
        code,
        name = $"Test biller {code}",
        category = "Internet",
        enabled,
        reason = "Integration test",
        services = new[]
        {
            new
            {
                name = "Home internet",
                amountEntry = "BillerSetsAmount",
                minAmount = min,
                maxAmount = max,
                fields = new[] { new { key = "subscriberNumber", label = "Subscriber number", pattern = "^[0-9]{6}$" } },
            },
        },
    };
}

public sealed record PaymentOutcome(HttpStatusCode Http, Guid PaymentId, string Reference, PaymentStatus Status, string? Code);
