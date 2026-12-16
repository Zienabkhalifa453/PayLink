using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PayLink.Api.IntegrationTests.Infrastructure;
using PayLink.Contracts.Billers;
using PayLink.MockBillers;
using PayLink.Modules.Accounts.Application;
using PayLink.Modules.Payments.Domain;

namespace PayLink.Api.IntegrationTests.Payments;

/// <summary>
/// What happens after a payment reaches the biller (E5, US-4.04 to US-4.06): refusals, timeouts, late answers,
/// TopUpNet callbacks and status inquiries, against the mock billers. The number the customer pays picks the
/// mock's scenario (GET / on the mock billers lists them).
/// </summary>
[Collection(MySqlCollection.Name)]
public sealed class BillerAnswersTests(MySqlApiFactory factory)
{
    [Fact]
    public async Task A_slow_water_biller_that_answers_in_time_completes_the_payment()
    {
        // US-5.02 AC1: AquaCo is slow, but within the live timeout.
        var (_, sara) = await factory.NewCustomerWithAsync(500m);
        var quote = await sara.QuoteWaterAsync();
        Assert.Equal((200.00m, 2.50m, 202.50m), (quote.Amount, quote.Fee, quote.Total));

        var paid = await sara.PayExpectingAsync(quote.QuoteId, HttpStatusCode.OK);

        Assert.Equal(PaymentStatus.Completed, paid.Status);
        Assert.Equal((297.50m, 0m), Balance(await sara.BalanceAsync()));
    }

    [Theory]
    [InlineData("0123456201", "ACCOUNT_CLOSED")] // Hard case #3 (US-5.02 AC2): a code PayLink knows.
    [InlineData("0123456299", "BILLER_REFUSED")] // US-5.02 AC3: a code PayLink does not know.
    public async Task A_water_biller_refusal_returns_the_money_with_a_clear_reason(string account, string code)
    {
        var (_, sara) = await factory.NewCustomerWithAsync(500m);

        var refused = await sara.PayExpectingAsync((await sara.QuoteWaterAsync(account)).QuoteId, HttpStatusCode.UnprocessableEntity);

        Assert.Equal((code, PaymentStatus.Refunded), (refused.Code, refused.Status));
        var payment = await sara.GetPaymentAsync(refused.PaymentId);
        Assert.Equal([PaymentStatus.Failed, PaymentStatus.Refunded], payment.History.Select(h => h.To).TakeLast(2));
        Assert.Equal((500m, 0m), Balance(await sara.BalanceAsync()));
    }

    [Fact]
    public async Task A_refused_connection_after_the_hold_is_failed_and_refunded()
    {
        // US-4.04 AC3, D-09: the biller never got the payment, so it is a refusal, not Unknown.
        var service = await factory.EnsureTestBillerAsync(TestBillerAdapter.NetLink);
        var (_, sara) = await factory.NewCustomerWithAsync(100m);

        var quote = await sara.QuoteAsync(service.Id, new { subscriberNumber = "907500" });
        var refused = await sara.PayExpectingAsync(quote.QuoteId, HttpStatusCode.UnprocessableEntity);

        Assert.Equal(("BILLER_UNREACHABLE", PaymentStatus.Refunded), (refused.Code, refused.Status));
        Assert.Equal((100m, 0m), Balance(await sara.BalanceAsync()));
    }

    [Fact]
    public async Task A_slow_biller_makes_the_payment_Unknown_then_its_late_answer_completes_it()
    {
        // Hard case #2 (US-4.05 AC1, D-32): ElectroCo answers after the live timeout (meter ending 912).
        var (_, sara) = await factory.NewCustomerWithAsync(1_000m);

        var pending = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync("01234567912")).QuoteId, HttpStatusCode.Accepted);

        Assert.Equal(PaymentStatus.Unknown, pending.Status);
        Assert.Equal((647.50m, 352.50m), Balance(await sara.BalanceAsync())); // The money stays held.

        await sara.WaitForStatusAsync(pending.PaymentId, PaymentStatus.Completed);
        Assert.Equal((647.50m, 0m), Balance(await sara.BalanceAsync()));
        var answers = await AnswersAsync(pending.PaymentId);
        Assert.Contains(answers, a => a is { Source: BillerAnswerSource.LateReply, Effect: BillerResultEffect.Applied });
    }

    [Fact]
    public async Task An_Unknown_payment_is_completed_by_a_status_inquiry()
    {
        // US-4.06 AC1, US-5.01 AC3: ElectroCo took it but never answered (meter ending 913); it is not sent again.
        var (_, sara) = await factory.NewCustomerWithAsync(1_000m);
        var pending = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync("01234567913")).QuoteId, HttpStatusCode.Accepted);
        Assert.Equal(PaymentStatus.Unknown, pending.Status);

        await factory.RunFollowUpsAsync(DateTimeOffset.UtcNow.AddMinutes(2)); // Past T+1 minute (D-30).

        Assert.Equal(PaymentStatus.Completed, (await sara.GetPaymentAsync(pending.PaymentId)).Status);
        Assert.Equal((647.50m, 0m), Balance(await sara.BalanceAsync()));
    }

    [Fact]
    public async Task An_Unknown_payment_refused_on_inquiry_is_refunded()
    {
        // US-4.06 AC2: ElectroCo refused it but never answered (meter ending 914); E-41 means a disconnected meter.
        var (_, sara) = await factory.NewCustomerWithAsync(1_000m);
        var pending = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync("01234567914")).QuoteId, HttpStatusCode.Accepted);

        await factory.RunFollowUpsAsync(DateTimeOffset.UtcNow.AddMinutes(2));

        var payment = await sara.GetPaymentAsync(pending.PaymentId);
        Assert.Equal((PaymentStatus.Refunded, "METER_DISCONNECTED"), (payment.Status, payment.FailureCode));
        Assert.Equal((1_000m, 0m), Balance(await sara.BalanceAsync()));
    }

    [Fact]
    public async Task An_Unknown_payment_gets_three_inquiries_then_waits_with_the_money_held()
    {
        // US-4.06 AC3, US-4.05 AC4: ElectroCo never answers anything (meter ending 915).
        var (_, sara) = await factory.NewCustomerWithAsync(1_000m);
        var pending = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync("01234567915")).QuoteId, HttpStatusCode.Accepted);

        for (var round = 0; round < 4; round++)
        {
            await factory.RunFollowUpsAsync(DateTimeOffset.UtcNow.AddMinutes(20)); // Past T+15: every inquiry is due.
        }

        Assert.Equal(PaymentStatus.Unknown, (await sara.GetPaymentAsync(pending.PaymentId)).Status);
        Assert.Equal((647.50m, 352.50m), Balance(await sara.BalanceAsync()));
        var followUp = await factory.WithPaymentsDbAsync(db => db.FollowUps.AsNoTracking().SingleAsync(f => f.PaymentId == pending.PaymentId));
        Assert.Equal((3, (DateTimeOffset?)null), (followUp.RequeryAttempts, followUp.NextRequeryAt));
        var inquiries = (await AnswersAsync(pending.PaymentId)).Count(a => a.Source == BillerAnswerSource.StatusQuery);
        Assert.Equal(3, inquiries);
    }

    [Fact]
    public async Task A_mobile_top_up_is_accepted_then_completed_by_the_callback()
    {
        // US-5.03 AC1, D-12: TopUpNet answers "accepted" at once and the result later.
        var (_, sara) = await factory.NewCustomerWithAsync(200m);

        var accepted = await sara.PayExpectingAsync((await sara.QuoteTopUpAsync(100m)).QuoteId, HttpStatusCode.Accepted);

        Assert.Equal(PaymentStatus.SentToBiller, accepted.Status);
        await sara.WaitForStatusAsync(accepted.PaymentId, PaymentStatus.Completed);
        Assert.Equal((98.50m, 0m), Balance(await sara.BalanceAsync()));
    }

    [Fact]
    public async Task A_second_success_callback_is_ignored_as_a_duplicate()
    {
        // Hard case #6 (US-5.03 AC2): TopUpNet sends "success" twice (phone ending 0098).
        var (_, sara) = await factory.NewCustomerWithAsync(200m);
        var accepted = await sara.PayExpectingAsync((await sara.QuoteTopUpAsync(100m, "01012340098")).QuoteId, HttpStatusCode.Accepted);

        await sara.WaitForStatusAsync(accepted.PaymentId, PaymentStatus.Completed);
        var callbacks = await CallbacksAsync(accepted.PaymentId, count: 2);

        Assert.Equal([BillerResultEffect.Applied, BillerResultEffect.Duplicate], callbacks.Select(c => c.Effect));
        Assert.Equal((98.50m, 0m), Balance(await sara.BalanceAsync())); // Charged once.
    }

    [Fact]
    public async Task A_failed_callback_returns_the_money()
    {
        // US-5.03 AC3: phone ending 0099; TN-17 means TopUpNet rejected the top-up.
        var (_, sara) = await factory.NewCustomerWithAsync(200m);
        var accepted = await sara.PayExpectingAsync((await sara.QuoteTopUpAsync(100m, "01012340099")).QuoteId, HttpStatusCode.Accepted);

        var refunded = await sara.WaitForStatusAsync(accepted.PaymentId, PaymentStatus.Refunded);

        Assert.Equal("TOPUP_REJECTED", refunded.FailureCode);
        Assert.Equal((200m, 0m), Balance(await sara.BalanceAsync()));
    }

    [Fact]
    public async Task A_failed_callback_after_success_is_a_conflict_and_changes_nothing()
    {
        // US-5.03 AC4, D-23: the first final answer wins (phone ending 0097).
        var (_, sara) = await factory.NewCustomerWithAsync(200m);
        var accepted = await sara.PayExpectingAsync((await sara.QuoteTopUpAsync(100m, "01012340097")).QuoteId, HttpStatusCode.Accepted);

        await sara.WaitForStatusAsync(accepted.PaymentId, PaymentStatus.Completed);
        var callbacks = await CallbacksAsync(accepted.PaymentId, count: 2);

        Assert.Equal([BillerResultEffect.Applied, BillerResultEffect.Conflict], callbacks.Select(c => c.Effect));
        Assert.Equal(PaymentStatus.Completed, (await sara.GetPaymentAsync(accepted.PaymentId)).Status);
        Assert.Equal((98.50m, 0m), Balance(await sara.BalanceAsync()));
    }

    [Fact]
    public async Task No_callback_within_the_callback_timeout_makes_the_payment_Unknown()
    {
        // US-4.05 AC3: TopUpNet accepted but never calls back (phone ending 0096); 30 minutes later it is Unknown.
        var (_, sara) = await factory.NewCustomerWithAsync(200m);
        var accepted = await sara.PayExpectingAsync((await sara.QuoteTopUpAsync(100m, "01012340096")).QuoteId, HttpStatusCode.Accepted);

        await factory.RunFollowUpsAsync(DateTimeOffset.UtcNow.AddMinutes(29));
        Assert.Equal(PaymentStatus.SentToBiller, (await sara.GetPaymentAsync(accepted.PaymentId)).Status);

        await factory.RunFollowUpsAsync(DateTimeOffset.UtcNow.AddMinutes(31));
        Assert.Equal(PaymentStatus.Unknown, (await sara.GetPaymentAsync(accepted.PaymentId)).Status);
        Assert.Equal((98.50m, 101.50m), Balance(await sara.BalanceAsync()));
    }

    [Fact]
    public async Task Callbacks_with_a_wrong_signature_or_an_unknown_reference_are_refused()
    {
        // D-23: only TopUpNet can sign; a reference PayLink never sent is rejected.
        var anonymous = factory.CreateClient();
        var body = JsonSerializer.SerializeToUtf8Bytes(new { reference = "PL-20261215-0000000000", transactionId = "T-1", status = "SUCCESS" });

        var forged = await anonymous.SendAsync(Callback(body, "sha256=" + new string('0', 64)));
        await forged.ShouldFailWithAsync(HttpStatusCode.Unauthorized, "INVALID_SIGNATURE");

        var unknown = await anonymous.SendAsync(Callback(body, TopUpNetApi.Sign(MySqlApiFactory.CallbackSecret, body)));
        await unknown.ShouldFailWithAsync(HttpStatusCode.NotFound, "UNKNOWN_REFERENCE");
    }

    private static HttpRequestMessage Callback(byte[] body, string signature)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/biller-integration/callbacks/topupnet")
        {
            Content = new ByteArrayContent(body),
        };
        request.Content.Headers.ContentType = new("application/json");
        request.Headers.Add(TopUpNetApi.SignatureHeader, signature);
        return request;
    }

    private Task<List<BillerAnswerRecord>> AnswersAsync(Guid paymentId) =>
        factory.WithPaymentsDbAsync(db => db.BillerAnswers.AsNoTracking()
            .Where(a => a.PaymentId == paymentId)
            .OrderBy(a => a.ReceivedAt)
            .ToListAsync());

    /// <summary>Waits until TopUpNet's callbacks for the payment have all arrived, then returns them in order.</summary>
    private async Task<List<BillerAnswerRecord>> CallbacksAsync(Guid paymentId, int count)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (true)
        {
            var callbacks = (await AnswersAsync(paymentId)).Where(a => a.Source == BillerAnswerSource.Callback).ToList();
            if (callbacks.Count >= count || DateTimeOffset.UtcNow > deadline)
            {
                return callbacks;
            }

            await Task.Delay(200);
        }
    }

    private static (decimal Available, decimal Held) Balance(WalletBalance balance) => (balance.Available, balance.Held);
}
