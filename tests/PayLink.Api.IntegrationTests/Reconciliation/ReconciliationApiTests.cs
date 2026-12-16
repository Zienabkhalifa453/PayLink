using System.Net;
using System.Net.Http.Json;
using PayLink.Api.IntegrationTests.Infrastructure;
using PayLink.Modules.Payments.Domain;

namespace PayLink.Api.IntegrationTests.Reconciliation;

/// <summary>
/// US-10.01, D-13, D-17: the nightly reconciliation through the real API, database and mock billers.
/// ElectroCo's settlement file for a day lists what it recorded as PAID that day; extra meter scenarios:
/// 916 refused in the reply but recorded PAID (hard case #7), 917 a different amount in the file,
/// 918 paid but left out of the file. QuietCo sends no files at all.
/// A run covers every payment of the day, other tests' too, so each test looks only at its own references.
/// </summary>
[Collection(MySqlCollection.Name)]
public sealed class ReconciliationApiTests(MySqlApiFactory factory)
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    [Fact]
    public async Task An_unknown_payment_listed_in_the_file_is_completed()
    {
        // Meter 915: ElectroCo took the payment but never answers, not even status inquiries.
        var (_, sara) = await factory.NewCustomerWithAsync(400m);
        var unknown = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync("01234567915")).QuoteId, HttpStatusCode.Accepted);

        var run = await (await factory.LoginAsSupportAsync()).ReconcileAsync("electroco", Today);

        var finding = run.FindingFor(unknown.Reference);
        Assert.Equal("Completed", run.Status);
        Assert.Equal("RESOLVED_COMPLETED", finding.Type);
        Assert.Equal("Applied", finding.Outcome);
        Assert.Equal(PaymentStatus.Completed, (await sara.GetPaymentAsync(unknown.PaymentId)).Status);
    }

    [Fact]
    public async Task An_unknown_payment_missing_from_the_file_is_refunded()
    {
        // Meter 914: ElectroCo refused it but the answer never came.
        var (_, sara) = await factory.NewCustomerWithAsync(400m);
        var unknown = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync("01234567914")).QuoteId, HttpStatusCode.Accepted);

        var run = await (await factory.LoginAsSupportAsync()).ReconcileAsync("electroco", Today);

        Assert.Equal("RESOLVED_REFUNDED", run.FindingFor(unknown.Reference).Type);
        Assert.Equal(PaymentStatus.Refunded, (await sara.GetPaymentAsync(unknown.PaymentId)).Status);
        Assert.Equal(400m, (await sara.BalanceAsync()).Available);
    }

    [Fact]
    public async Task A_refunded_payment_the_biller_lists_as_paid_is_flagged_and_stays_refunded()
    {
        // Hard case #7, meter 916.
        var (_, sara) = await factory.NewCustomerWithAsync(400m);
        var refused = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync("01234567916")).QuoteId, HttpStatusCode.UnprocessableEntity);

        var run = await (await factory.LoginAsSupportAsync()).ReconcileAsync("electroco", Today);

        var finding = run.FindingFor(refused.Reference);
        Assert.Equal("REFUNDED_BUT_PAID", finding.Type);
        Assert.Equal("Refunded", finding.PayLinkStatus);
        Assert.Null(finding.Outcome);
        Assert.Equal(PaymentStatus.Refunded, (await sara.GetPaymentAsync(refused.PaymentId)).Status);
    }

    [Fact]
    public async Task Completed_payments_the_file_disagrees_with_are_flagged()
    {
        var (_, sara) = await factory.NewCustomerWithAsync(800m);
        var otherAmount = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync("01234567917")).QuoteId, HttpStatusCode.OK);
        var leftOut = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync("01234567918")).QuoteId, HttpStatusCode.OK);

        var run = await (await factory.LoginAsSupportAsync()).ReconcileAsync("electroco", Today);

        var mismatch = run.FindingFor(otherAmount.Reference);
        Assert.Equal("AMOUNT_MISMATCH", mismatch.Type);
        Assert.Equal(350.00m, mismatch.PayLinkAmount);
        Assert.Equal(351.00m, mismatch.BillerAmount);
        Assert.Equal("MISSING_IN_FILE", run.FindingFor(leftOut.Reference).Type);
        Assert.Equal(PaymentStatus.Completed, (await sara.GetPaymentAsync(leftOut.PaymentId)).Status);
    }

    [Fact]
    public async Task A_payment_that_agrees_with_the_file_raises_nothing()
    {
        var (_, sara) = await factory.NewCustomerWithAsync(400m);
        var paid = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);

        var run = await (await factory.LoginAsSupportAsync()).ReconcileAsync("electroco", Today);

        Assert.DoesNotContain(run.Findings, f => f.Reference == paid.Reference);
        Assert.True(run.Matched >= 1);
        Assert.True(run.FileLines >= 1);
    }

    [Fact]
    public async Task Water_and_top_up_files_are_read_in_their_own_formats()
    {
        // One adapter per biller reads its file: AquaCo SOAP with CSV inside, TopUpNet JSON with a status per line.
        var (_, sara) = await factory.NewCustomerWithAsync(400m);
        var water = await sara.PayExpectingAsync((await sara.QuoteWaterAsync()).QuoteId, HttpStatusCode.OK);
        var topUp = await sara.PayExpectingAsync((await sara.QuoteTopUpAsync(20.00m)).QuoteId, HttpStatusCode.Accepted);
        await sara.WaitForStatusAsync(topUp.PaymentId, PaymentStatus.Completed);
        var support = await factory.LoginAsSupportAsync();

        var aquaco = await support.ReconcileAsync("aquaco", Today);
        var topupnet = await support.ReconcileAsync("topupnet", Today);

        Assert.Equal("Completed", aquaco.Status);
        Assert.DoesNotContain(aquaco.Findings, f => f.Reference == water.Reference);
        Assert.Equal("Completed", topupnet.Status);
        Assert.DoesNotContain(topupnet.Findings, f => f.Reference == topUp.Reference);
    }

    [Fact]
    public async Task Before_the_file_is_due_a_missing_file_means_waiting()
    {
        var support = await factory.LoginAsSupportAsync();
        await factory.EnsureTestBillerAsync("quietco");

        var run = await support.ReconcileAsync("quietco", Today);

        Assert.Equal("Waiting", run.Status);
        Assert.Empty(run.Findings);
    }

    [Fact]
    public async Task After_the_file_is_due_a_missing_file_is_flagged()
    {
        // D-17: the file for two days ago was due yesterday morning.
        var support = await factory.LoginAsSupportAsync();
        await factory.EnsureTestBillerAsync("quietco");

        var run = await support.ReconcileAsync("quietco", Today.AddDays(-2));

        Assert.Equal("FileMissing", run.Status);
        Assert.Equal("FILE_MISSING", Assert.Single(run.Findings).Type);
    }

    [Fact]
    public async Task Support_can_read_a_run_again_and_list_runs()
    {
        var support = await factory.LoginAsSupportAsync();
        var run = await support.ReconcileAsync("electroco", Today);

        var again = await support.GetFromJsonAsync<ReconciliationRunView>($"/api/reconciliation/runs/{run.Id}", TestApi.Json);
        var list = await support.GetFromJsonAsync<List<ReconciliationRunView>>(
            $"/api/reconciliation/runs?billerCode=electroco&date={Today:yyyy-MM-dd}", TestApi.Json);

        Assert.Equal(run.Findings.Count, again!.Findings.Count);
        Assert.Contains(list!, r => r.Id == run.Id);
    }

    [Fact]
    public async Task Customers_cannot_run_reconciliation()
    {
        var (_, sara) = await factory.NewCustomerAsync();

        var response = await sara.PostAsJsonAsync("/api/reconciliation/runs", new { billerCode = "electroco", date = Today });

        await response.ShouldFailWithAsync(HttpStatusCode.Forbidden, "FORBIDDEN");
    }
}

public sealed record ReconciliationRunView(
    Guid Id,
    string BillerCode,
    DateOnly BusinessDate,
    string Status,
    DateTimeOffset StartedAt,
    int FileLines,
    int Matched,
    List<ReconciliationFindingView> Findings)
{
    public ReconciliationFindingView FindingFor(string reference)
    {
        var finding = Findings.SingleOrDefault(f => f.Reference == reference);
        Assert.True(finding is not null, $"The run has no finding for {reference}: {string.Join(", ", Findings.Select(f => $"{f.Type} {f.Reference}"))}");
        return finding;
    }
}

/// <param name="Outcome">What applying a resolution did to the payment (Applied, Duplicate, Conflict...); null for a flag.</param>
public sealed record ReconciliationFindingView(
    string Type,
    string? Reference,
    Guid? PaymentId,
    string? PayLinkStatus,
    decimal? PayLinkAmount,
    decimal? BillerAmount,
    string? BillerReference,
    string? Outcome);

internal static class ReconciliationApi
{
    public static async Task<ReconciliationRunView> ReconcileAsync(this HttpClient staff, string billerCode, DateOnly date)
    {
        var response = await staff.PostAsJsonAsync("/api/reconciliation/runs", new { billerCode, date });
        await response.ShouldBeAsync(HttpStatusCode.Created);
        return await response.ReadAsync<ReconciliationRunView>();
    }
}
