using System.Net;
using Microsoft.Extensions.Logging;
using PayLink.Api.IntegrationTests.Infrastructure;
using PayLink.Api.IntegrationTests.Reconciliation;
using PayLink.MockBillers;
using PayLink.Modules.Payments.Application;
using PayLink.Modules.Payments.Domain;

namespace PayLink.Api.IntegrationTests.Billers;

/// <summary>
/// US-5.05, D-27, NFR-04: ElectroCo changes its API (v2: amounts in piasters, signed requests). The switch is
/// billers.electroco.api_version (Billers:ElectroCo:ApiVersion), changed here while the API runs. Nothing
/// outside ElectroCo's adapter and configuration may need to change: these tests use the same payment,
/// reconciliation and wallet APIs as every other test.
/// </summary>
[Collection(MySqlCollection.Name)]
public sealed class ElectroCoV2Tests(MySqlApiFactory factory)
{
    private const string ApiVersion = "Billers:ElectroCo:ApiVersion";

    private static readonly Dictionary<string, string?> _v2 = new() { [ApiVersion] = "v2" };

    private static readonly Dictionary<string, string?> _v2WithWrongKey = new()
    {
        [ApiVersion] = "v2",
        ["Billers:ElectroCo:SigningKey"] = "a-key-electroco-never-issued",
    };

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    [Fact]
    public async Task With_api_v2_ElectroCo_gets_piasters_in_a_signed_request_and_the_payment_completes()
    {
        // AC1: Sara pays 350.00 EGP; ElectroCo receives 35000 piasters; Sara sees 350.00.
        using var v2 = factory.UseSettings(_v2);
        var (_, sara) = await factory.NewCustomerWithAsync(400m);

        var quote = await sara.QuoteElectricityAsync();
        var paid = await sara.PayExpectingAsync(quote.QuoteId, HttpStatusCode.OK);

        Assert.Equal((350.00m, 2.50m, 352.50m), (quote.Amount, quote.Fee, quote.Total));
        Assert.Equal(PaymentStatus.Completed, paid.Status);
        var atElectroCo = ElectroCoRecord(paid.Reference);
        Assert.Equal(("v2", 35_000m, 350.00m), (atElectroCo.ApiVersion, atElectroCo.ReceivedAmount, atElectroCo.Amount));
        var payment = await sara.GetPaymentAsync(paid.PaymentId);
        Assert.Equal((350.00m, atElectroCo.Receipt), (payment.Amount, payment.BillerReference));
        Assert.Equal(47.50m, (await sara.BalanceAsync()).Available);
    }

    [Fact]
    public async Task A_rejected_signature_fails_the_payment_returns_the_money_and_is_logged()
    {
        // AC2: ElectroCo rejects the signature -> Failed -> Refunded, and the error is logged.
        var (_, sara) = await factory.NewCustomerWithAsync(400m);
        QuoteView quote;
        using (factory.UseSettings(_v2))
        {
            quote = await sara.QuoteElectricityAsync();
        }

        using var wrongKey = factory.UseSettings(_v2WithWrongKey);
        var refused = await sara.PayExpectingAsync(quote.QuoteId, HttpStatusCode.UnprocessableEntity);

        Assert.Equal(("BILLER_SIGNATURE_REJECTED", PaymentStatus.Refunded), (refused.Code, refused.Status));
        var payment = await sara.GetPaymentAsync(refused.PaymentId);
        Assert.Equal([PaymentStatus.Failed, PaymentStatus.Refunded], payment.History.Select(h => h.To).TakeLast(2));
        Assert.Equal(400m, (await sara.BalanceAsync()).Available);
        Assert.Null(factory.MockPayments.Find("electroco", refused.Reference)); // ElectroCo took nothing.
        Assert.Contains(factory.Logs.Entries, log =>
            log.Level >= LogLevel.Error
            && log.Category.EndsWith("ElectroCoAdapter", StringComparison.Ordinal)
            && log.Message.Contains(refused.Reference, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_rejected_signature_on_a_bill_inquiry_gives_no_quote()
    {
        // D-35: no Quote without the biller's answer.
        using var wrongKey = factory.UseSettings(_v2WithWrongKey);
        var (_, sara) = await factory.NewCustomerWithAsync(400m);

        var response = await sara.RequestQuoteAsync(PaymentsApi.ElectroCo, new { meterNumber = PaymentsApi.Meter });

        await response.ShouldFailWithAsync(HttpStatusCode.ServiceUnavailable, "BILLER_UNAVAILABLE");
    }

    [Fact]
    public async Task Switching_back_to_v1_completes_payments_with_no_other_change()
    {
        // AC4: the same switch, back to v1.
        var (_, sara) = await factory.NewCustomerWithAsync(800m);
        PaymentOutcome onV2;
        using (factory.UseSettings(_v2))
        {
            onV2 = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        }

        using var v1 = factory.UseSettings(new Dictionary<string, string?> { [ApiVersion] = "v1" });
        var onV1 = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);

        Assert.Equal((PaymentStatus.Completed, PaymentStatus.Completed), (onV2.Status, onV1.Status));
        Assert.Equal("v2", ElectroCoRecord(onV2.Reference).ApiVersion);
        var atElectroCo = ElectroCoRecord(onV1.Reference);
        Assert.Equal(("v1", 350.00m), (atElectroCo.ApiVersion, atElectroCo.ReceivedAmount));
        Assert.Equal(95.00m, (await sara.BalanceAsync()).Available);
    }

    [Fact]
    public async Task With_api_v2_a_status_inquiry_finds_a_payment_whose_answer_was_lost()
    {
        // US-4.06 AC1 on v2: meter ending 913, taken but never answered; the signed status inquiry says PAID.
        using var v2 = factory.UseSettings(_v2);
        var (_, sara) = await factory.NewCustomerWithAsync(400m);
        var pending = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync("01234567913")).QuoteId, HttpStatusCode.Accepted);

        await factory.RunFollowUpsAsync(DateTimeOffset.UtcNow.AddMinutes(2));

        Assert.Equal(PaymentStatus.Completed, (await sara.GetPaymentAsync(pending.PaymentId)).Status);
        Assert.Equal("v2", ElectroCoRecord(pending.Reference).ApiVersion);
    }

    [Fact]
    public async Task With_api_v2_the_settlement_file_in_piasters_is_read_in_pounds()
    {
        // US-10.01 on v2: a matching payment raises nothing; meter 917 is 1.00 more in the file.
        using var v2 = factory.UseSettings(_v2);
        var (_, sara) = await factory.NewCustomerWithAsync(800m);
        var paid = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        var otherAmount = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync("01234567917")).QuoteId, HttpStatusCode.OK);

        var run = await (await factory.LoginAsSupportAsync()).ReconcileAsync("electroco", Today);

        Assert.Equal("v2", ElectroCoRecord(paid.Reference).ApiVersion);
        Assert.Equal("Completed", run.Status);
        Assert.DoesNotContain(run.Findings, f => f.Reference == paid.Reference);
        var mismatch = run.FindingFor(otherAmount.Reference);
        Assert.Equal(("AMOUNT_MISMATCH", 350.00m, 351.00m), (mismatch.Type, mismatch.PayLinkAmount, mismatch.BillerAmount));
    }

    [Fact]
    public async Task With_api_v2_a_settlement_file_refused_for_its_signature_is_not_read()
    {
        // The v2 file is fetched with a signed request too: refused, it counts as not there yet (D-17: wait).
        using var wrongKey = factory.UseSettings(_v2WithWrongKey);

        var run = await (await factory.LoginAsSupportAsync()).ReconcileAsync("electroco", Today);

        Assert.Equal(("Waiting", 0), (run.Status, run.FileLines));
    }

    private MockPayment ElectroCoRecord(string reference)
    {
        var payment = factory.MockPayments.Find("electroco", reference);
        Assert.True(payment is not null, $"ElectroCo has no record of {reference}.");
        return payment;
    }
}
