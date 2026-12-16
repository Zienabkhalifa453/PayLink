using System.Net;
using System.Net.Http.Json;
using PayLink.Api.IntegrationTests.Infrastructure;

namespace PayLink.Api.IntegrationTests.Payments;

/// <summary>US-6.02 and US-6.03 AC3: the VELOCITY block, through the real API, wallet and database.</summary>
[Collection(MySqlCollection.Name)]
public sealed class VelocityBlockApiTests(MySqlApiFactory factory)
{
    [Fact]
    public async Task The_sixth_payment_sets_a_ten_minute_block_that_support_can_see()
    {
        var (customer, sara) = await factory.NewCustomerWithAsync(100m);
        await sara.PayTopUpsAsync(5);
        var sixth = await sara.PayExpectingAsync((await sara.QuoteTopUpAsync(10.00m)).QuoteId, HttpStatusCode.UnprocessableEntity);

        var block = await (await factory.LoginAsSupportAsync()).VelocityBlockAsync(customer.Id);

        Assert.Equal("VELOCITY_BLOCKED", sixth.Code);
        Assert.True(block.Blocked);
        Assert.InRange(block.BlockedUntil!.Value, DateTimeOffset.UtcNow.AddMinutes(9), DateTimeOffset.UtcNow.AddMinutes(11));
    }

    [Fact]
    public async Task During_a_velocity_block_top_ups_still_work()
    {
        // AC3: the block stops payments only.
        var (_, sara) = await factory.NewCustomerWithAsync(100m);
        await sara.PayTopUpsAsync(6);

        await (await sara.CardTopUpAsync(50m)).ShouldBeAsync(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Lifting_a_manual_block_leaves_the_velocity_block_in_place()
    {
        // US-6.03 AC3: support removes only the MANUAL block.
        var (customer, sara) = await factory.NewCustomerWithAsync(100m);
        await sara.PayTopUpsAsync(6);
        var support = await factory.LoginAsSupportAsync();
        await (await support.PostAsJsonAsync($"/api/accounts/{customer.Id}/block", new { reason = "Phone stolen" })).ShouldBeAsync(HttpStatusCode.OK);
        await (await support.PostAsJsonAsync($"/api/accounts/{customer.Id}/unblock", new { reason = "Phone found" })).ShouldBeAsync(HttpStatusCode.OK);

        var next = await sara.PayExpectingAsync((await sara.QuoteTopUpAsync(10.00m)).QuoteId, HttpStatusCode.UnprocessableEntity);

        Assert.Equal("VELOCITY_BLOCKED", next.Code);
        Assert.True((await support.VelocityBlockAsync(customer.Id)).Blocked);
    }

    [Fact]
    public async Task A_resent_request_does_not_count_toward_the_block()
    {
        // AC4: 5 payments plus a resend of one of them with the same Idempotency-Key.
        var (customer, sara) = await factory.NewCustomerWithAsync(100m);
        var quote = await sara.QuoteTopUpAsync(10.00m);
        await sara.PayExpectingAsync(quote.QuoteId, HttpStatusCode.Accepted, key: "resend-me");
        await sara.PayTopUpsAsync(4);

        // The callback may have completed it by now, so the replay answers 200 or 202: the same payment either way.
        var resend = await sara.PayAsync(quote.QuoteId, "resend-me");
        Assert.Contains(resend.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Accepted });

        Assert.False((await (await factory.LoginAsSupportAsync()).VelocityBlockAsync(customer.Id)).Blocked);
    }

    [Fact]
    public async Task A_customer_cannot_read_velocity_blocks()
    {
        var (customer, sara) = await factory.NewCustomerAsync();

        var response = await sara.GetAsync(new Uri($"/api/fraud/customers/{customer.Id}/velocity-block", UriKind.Relative));

        await response.ShouldFailWithAsync(HttpStatusCode.Forbidden, "FORBIDDEN");
    }
}

public sealed record VelocityBlockView(Guid CustomerId, bool Blocked, DateTimeOffset? BlockedUntil);

internal static class VelocityBlockApi
{
    /// <summary>Pays <paramref name="count"/> mobile top-ups of 10.00, one after the other (each answers 202 or 422).</summary>
    public static async Task PayTopUpsAsync(this HttpClient customer, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var quote = await customer.QuoteTopUpAsync(10.00m);
            await customer.PayAsync(quote.QuoteId);
        }
    }

    public static async Task<VelocityBlockView> VelocityBlockAsync(this HttpClient staff, Guid customerId)
    {
        var response = await staff.GetAsync(new Uri($"/api/fraud/customers/{customerId}/velocity-block", UriKind.Relative));
        await response.ShouldBeAsync(HttpStatusCode.OK);
        return await response.ReadAsync<VelocityBlockView>();
    }
}
