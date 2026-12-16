using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Api.IntegrationTests.Infrastructure;
using PayLink.Api.IntegrationTests.Payments;
using PayLink.Modules.Payments.Domain;
using PayLink.Modules.Payments.Infrastructure;

namespace PayLink.Api.IntegrationTests.Reporting;

/// <summary>
/// US-10.02 (FR-28, D-01, D-21, D-39): an Admin sees the totals of one business day, the calendar day in Cairo:
/// payments, value, fees earned, commissions paid, Reversals and commission clawbacks as separate lines,
/// gross and net, and failures per biller. A payment counts on the day it reached its final state.
/// </summary>
[Collection(MySqlCollection.Name)]
public sealed class DailyTotalsTests(MySqlApiFactory factory)
{
    [Fact]
    public async Task The_totals_show_payments_fees_commissions_and_failures_per_biller()
    {
        // AC1: 3 Completed ElectroCo payments of 352.50 (one by an agent) and 1 refused AquaCo payment.
        // Other tests pay today too, so the test compares the totals before and after its own payments.
        var admin = await factory.LoginAsAdminAsync();
        var before = await admin.DailyTotalsAsync();

        var (_, sara) = await factory.NewCustomerWithAsync(1_000m);
        await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        var (omar, _) = await factory.NewCustomerAsync("Omar");
        var (_, agent) = await factory.NewAgentWithAsync(1_000m);
        await agent.PayExpectingAsync((await agent.QuoteForCustomerAsync(omar.Phone)).QuoteId, HttpStatusCode.OK);
        await sara.PayExpectingAsync((await sara.QuoteWaterAsync("0123456201")).QuoteId, HttpStatusCode.UnprocessableEntity);

        var after = await admin.DailyTotalsAsync();

        Assert.Equal(before.Date, after.Date);
        Assert.Equal("Africa/Cairo", after.TimeZone);
        Assert.Equal(3, after.Payments - before.Payments);
        Assert.Equal(1_057.50m, after.Value - before.Value);
        Assert.Equal(7.50m, after.FeesEarned - before.FeesEarned);
        Assert.Equal(1.00m, after.CommissionsPaid - before.CommissionsPaid);
        Assert.Equal((0.00m, 0.00m), (after.Reversals - before.Reversals, after.CommissionClawbacks - before.CommissionClawbacks));
        Assert.Equal(1_057.50m, after.NetValue - before.NetValue); // No Reversals: gross = net (D-39).
        Assert.Equal(6.50m, after.NetFeeIncome - before.NetFeeIncome); // 7.50 fees - 1.00 commission.
        Assert.Equal(1, after.Failures - before.Failures);

        var electroCo = (Biller(after, "electroco"), Biller(before, "electroco"));
        Assert.Equal((3, 1_057.50m, 7.50m, 0), Delta(electroCo));
        var aquaCo = (Biller(after, "aquaco"), Biller(before, "aquaco"));
        Assert.Equal((0, 0.00m, 0.00m, 1), Delta(aquaCo));
    }

    [Fact]
    public async Task A_payment_counts_on_the_Cairo_day_it_completed()
    {
        // AC2: 23:59:59 on 24 Nov 2025 in Cairo (UTC+2) counts on 24 Nov; 00:00:00 on 25 Nov does not.
        await CompletedAtAsync(new DateTimeOffset(2025, 11, 24, 21, 59, 59, TimeSpan.Zero));
        await CompletedAtAsync(new DateTimeOffset(2025, 11, 24, 22, 0, 0, TimeSpan.Zero));
        var admin = await factory.LoginAsAdminAsync();

        var dayOne = await admin.DailyTotalsAsync(new DateOnly(2025, 11, 24));
        var dayTwo = await admin.DailyTotalsAsync(new DateOnly(2025, 11, 25));

        Assert.Equal((new DateOnly(2025, 11, 24), 1, 352.50m), (dayOne.Date, dayOne.Payments, dayOne.Value));
        Assert.Equal((new DateOnly(2025, 11, 25), 1, 352.50m), (dayTwo.Date, dayTwo.Payments, dayTwo.Value));
    }

    [Fact]
    public async Task A_day_without_payments_shows_zeros()
    {
        // AC3.
        var totals = await (await factory.LoginAsAdminAsync()).DailyTotalsAsync(new DateOnly(2020, 1, 1));

        Assert.Equal((0, 0.00m, 0.00m, 0.00m, 0), (totals.Payments, totals.Value, totals.FeesEarned, totals.CommissionsPaid, totals.Failures));
        Assert.Equal((0.00m, 0.00m, 0.00m, 0.00m), (totals.Reversals, totals.CommissionClawbacks, totals.NetValue, totals.NetFeeIncome));
        Assert.Empty(totals.Billers);
    }

    [Fact]
    public async Task Only_an_admin_sees_the_totals()
    {
        // AC4 (D-21).
        var support = await factory.LoginAsSupportAsync();
        var (_, sara) = await factory.NewCustomerAsync();

        await (await support.GetAsync(DailyTotalsApi.Url(null))).ShouldFailWithAsync(HttpStatusCode.Forbidden, "FORBIDDEN");
        await (await sara.GetAsync(DailyTotalsApi.Url(null))).ShouldFailWithAsync(HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task A_date_that_is_not_a_date_is_refused()
    {
        var admin = await factory.LoginAsAdminAsync();

        await (await admin.GetAsync("/api/reports/daily-totals?date=24-11-2025")).ShouldFailWithAsync(HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    private static BillerTotalsView Biller(DailyTotalsView totals, string code) =>
        totals.Billers.SingleOrDefault(b => b.BillerCode == code) ?? new BillerTotalsView(code, 0, 0m, 0m, 0);

    private static (int, decimal, decimal, int) Delta((BillerTotalsView After, BillerTotalsView Before) b) =>
        (b.After.Payments - b.Before.Payments, b.After.Value - b.Before.Value, b.After.Fees - b.Before.Fees, b.After.Failures - b.Before.Failures);

    /// <summary>An ElectroCo payment of 350.00 + 2.50 that completed at <paramref name="at"/>.</summary>
    private async Task CompletedAtAsync(DateTimeOffset at)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
        var payment = Payment.Initiate(
            new NewPayment(Guid.NewGuid(), null, PaymentsApi.ElectroCo, "electroco", PaymentsApi.Meter, 350.00m, 2.50m), at);
        payment.MarkFundsHeld(at);
        payment.MarkSentToBiller(at);
        Assert.Equal(TransitionResult.Applied, payment.Complete("EC-TEST", at));
        db.Payments.Add(payment);
        await db.SaveChangesAsync();
    }
}

public sealed record DailyTotalsView(
    DateOnly Date,
    string TimeZone,
    int Payments,
    decimal Value,
    decimal FeesEarned,
    decimal CommissionsPaid,
    decimal Reversals,
    decimal CommissionClawbacks,
    decimal NetValue,
    decimal NetFeeIncome,
    int Failures,
    IReadOnlyList<BillerTotalsView> Billers);

public sealed record BillerTotalsView(string BillerCode, int Payments, decimal Value, decimal Fees, int Failures);

public static class DailyTotalsApi
{
    public static string Url(DateOnly? date) =>
        date is { } day ? $"/api/reports/daily-totals?date={day:yyyy-MM-dd}" : "/api/reports/daily-totals";

    public static async Task<DailyTotalsView> DailyTotalsAsync(this HttpClient admin, DateOnly? date = null)
    {
        ArgumentNullException.ThrowIfNull(admin);
        var response = await admin.GetAsync(Url(date));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<DailyTotalsView>(TestApi.Json))!;
    }
}
