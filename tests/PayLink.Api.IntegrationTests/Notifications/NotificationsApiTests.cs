using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Api.IntegrationTests.Infrastructure;
using PayLink.Modules.Notifications.Application;
using PayLink.Modules.Payments.Domain;

namespace PayLink.Api.IntegrationTests.Notifications;

/// <summary>
/// US-8.01 and US-8.02: SMS + push after a final result, with retries, through the real API, database and
/// event bus. The mock SMS/push provider picks a scenario from the phone number's last 4 digits:
/// 0991 SMS provider down (hard case #5), 0992 SMS fails once and then works, anything else delivered.
/// </summary>
[Collection(MySqlCollection.Name)]
public sealed class NotificationsApiTests(MySqlApiFactory factory)
{
    private const string SmsDown = "0991";
    private const string SmsFailsOnce = "0992";

    [Fact]
    public async Task A_completed_payment_sends_an_sms_and_a_push_with_reference_biller_and_total()
    {
        // US-8.01 AC1.
        var (customer, sara) = await factory.NewCustomerWithAsync(400m);
        var payment = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);

        var sent = await sara.WaitForNotificationsAsync(payment.PaymentId, all => all.Count == 2 && all.All(n => n.Status == "Delivered"));

        Assert.Equal(["Push", "Sms"], sent.Select(n => n.Channel).Order());
        Assert.All(sent, n =>
        {
            Assert.Equal(customer.Phone, n.Recipient);
            Assert.Equal(1, n.Attempts);
            Assert.Contains(payment.Reference, n.Text, StringComparison.Ordinal);
            Assert.Contains("ElectroCo", n.Text, StringComparison.Ordinal);
            Assert.Contains("352.50", n.Text, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task A_failed_payment_gives_the_reason_and_says_the_money_was_returned()
    {
        // US-8.01 AC2: meter ending 999, refused by ElectroCo, Failed -> Refunded.
        var (_, sara) = await factory.NewCustomerWithAsync(400m);
        var outcome = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync("01234567999")).QuoteId, HttpStatusCode.UnprocessableEntity);
        var payment = await sara.GetPaymentAsync(outcome.PaymentId);

        var sent = await sara.WaitForNotificationsAsync(payment.PaymentId, all => all.Count == 2);

        Assert.All(sent, n =>
        {
            Assert.Equal("Payment failed", n.Title);
            Assert.Contains(payment.FailureReason!, n.Text, StringComparison.Ordinal);
            Assert.Contains("returned to your wallet", n.Text, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Rejected_and_unknown_payments_send_nothing()
    {
        // US-8.01 AC3. Events are handled in order, so once a later payment's messages exist,
        // anything for the earlier two would exist too.
        var (_, sara) = await factory.NewCustomerWithAsync(800m);
        var unknown = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync("01234567915")).QuoteId, HttpStatusCode.Accepted);
        var (_, broke) = await factory.NewCustomerAsync();
        var rejected = await broke.PayExpectingAsync((await broke.QuoteElectricityAsync()).QuoteId, HttpStatusCode.UnprocessableEntity);
        var later = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        await sara.WaitForNotificationsAsync(later.PaymentId, all => all.Count == 2);

        Assert.Equal(PaymentStatus.Unknown, (await sara.GetPaymentAsync(unknown.PaymentId)).Status);
        Assert.Equal(PaymentStatus.Rejected, rejected.Status);
        Assert.Empty(await sara.NotificationsAsync(unknown.PaymentId));
        Assert.Empty(await broke.NotificationsAsync(rejected.PaymentId));
    }

    [Fact]
    public async Task When_the_sms_provider_stays_down_the_sms_is_undelivered_after_four_attempts_and_the_payment_is_untouched()
    {
        // Hard case #5, US-8.02 AC1 and AC3: 3 retries (30 s, 60 s, 120 s), then UNDELIVERED; support can see it.
        var (_, sara) = await factory.NewCustomerOnPhoneAsync(SmsDown);
        var payment = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        var first = await sara.WaitForNotificationsAsync(payment.PaymentId, all => all.Count == 2 && all.Any(n => n.Attempts == 1 && n.Channel == "Sms"));
        var start = DateTimeOffset.UtcNow;

        await factory.RunNotificationRetriesAsync(start.AddMinutes(1));
        await factory.RunNotificationRetriesAsync(start.AddMinutes(3));
        await factory.RunNotificationRetriesAsync(start.AddMinutes(10));
        await factory.RunNotificationRetriesAsync(start.AddHours(1));

        var support = await factory.LoginAsSupportAsync();
        var seen = await support.NotificationsAsync(payment.PaymentId);
        var sms = seen.Single(n => n.Channel == "Sms");
        Assert.Equal("Pending", first.Single(n => n.Channel == "Sms").Status);
        Assert.Equal("Undelivered", sms.Status);
        Assert.Equal(4, sms.Attempts);
        Assert.Null(sms.NextAttemptAt);
        Assert.NotNull(sms.LastError);
        Assert.Equal("Delivered", seen.Single(n => n.Channel == "Push").Status);
        Assert.Equal(PaymentStatus.Completed, (await sara.GetPaymentAsync(payment.PaymentId)).Status);
    }

    [Fact]
    public async Task An_sms_that_fails_once_is_delivered_by_the_first_retry()
    {
        // US-8.02 AC2.
        var (_, sara) = await factory.NewCustomerOnPhoneAsync(SmsFailsOnce);
        var payment = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        var first = await sara.WaitForNotificationsAsync(payment.PaymentId, all => all.Any(n => n.Channel == "Sms" && n.Attempts == 1));
        var retryAt = first.Single(n => n.Channel == "Sms").NextAttemptAt!.Value;

        await factory.RunNotificationRetriesAsync(retryAt.AddSeconds(-1));
        var tooEarly = (await sara.NotificationsAsync(payment.PaymentId)).Single(n => n.Channel == "Sms");
        await factory.RunNotificationRetriesAsync(retryAt);
        var sms = (await sara.NotificationsAsync(payment.PaymentId)).Single(n => n.Channel == "Sms");

        Assert.Equal(1, tooEarly.Attempts);
        Assert.Equal("Delivered", sms.Status);
        Assert.Equal(2, sms.Attempts);
    }

    [Fact]
    public async Task A_customer_sees_their_own_messages_newest_first()
    {
        var (_, sara) = await factory.NewCustomerWithAsync(800m);
        var older = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        var newer = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        await sara.WaitForNotificationsAsync(newer.PaymentId, all => all.Count == 2);

        var mine = await sara.GetFromJsonAsync<List<NotificationView>>("/api/notifications/me", TestApi.Json);

        Assert.Equal(4, mine!.Count);
        Assert.Equal([newer.PaymentId, newer.PaymentId, older.PaymentId, older.PaymentId], mine.Select(n => n.PaymentId));
    }

    [Fact]
    public async Task A_customer_cannot_read_another_customers_messages()
    {
        var (_, sara) = await factory.NewCustomerWithAsync(400m);
        var payment = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        await sara.WaitForNotificationsAsync(payment.PaymentId, all => all.Count == 2);
        var (_, omar) = await factory.NewCustomerAsync("Omar");

        var response = await omar.GetAsync(new Uri($"/api/notifications?paymentId={payment.PaymentId}", UriKind.Relative));

        await response.ShouldFailWithAsync(HttpStatusCode.Forbidden, "FORBIDDEN");
    }
}

public sealed record NotificationView(
    Guid Id,
    Guid PaymentId,
    string Channel,
    string Recipient,
    string Title,
    string Text,
    string Status,
    int Attempts,
    DateTimeOffset? NextAttemptAt,
    string? LastError,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DeliveredAt);

internal static class NotificationsApi
{
    private static int _phoneCounter;

    /// <summary>A customer with 400.00 whose phone ends with <paramref name="lastFour"/>, which picks the mock provider's scenario.</summary>
    public static async Task<(Guid CustomerId, HttpClient Client)> NewCustomerOnPhoneAsync(this MySqlApiFactory factory, string lastFour)
    {
        var phone = $"015{Random.Shared.Next(10, 99)}{Interlocked.Increment(ref _phoneCounter) % 100:D2}{lastFour}";
        var customer = await factory.CreateClient().RegisterCustomerAsync(phone);
        var client = await factory.LoginAsync(phone);
        await (await client.CardTopUpAsync(400m)).ShouldBeAsync(HttpStatusCode.OK);
        return (customer.Id, client);
    }

    public static async Task<List<NotificationView>> NotificationsAsync(this HttpClient client, Guid paymentId)
    {
        var response = await client.GetAsync(new Uri($"/api/notifications?paymentId={paymentId}", UriKind.Relative));
        await response.ShouldBeAsync(HttpStatusCode.OK);
        return await response.ReadAsync<List<NotificationView>>();
    }

    /// <summary>The messages are sent in the background after the payment ends: waits until they look as expected.</summary>
    public static async Task<List<NotificationView>> WaitForNotificationsAsync(
        this HttpClient client, Guid paymentId, Func<List<NotificationView>, bool> done, int seconds = 15)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(seconds);
        while (true)
        {
            var sent = await client.NotificationsAsync(paymentId);
            if (done(sent))
            {
                return sent;
            }

            if (DateTimeOffset.UtcNow > deadline)
            {
                Assert.Fail($"After {seconds} s the messages for {paymentId} are: "
                    + string.Join(", ", sent.Select(n => $"{n.Channel} {n.Status} x{n.Attempts}")));
            }

            await Task.Delay(200);
        }
    }

    /// <summary>Runs one retry round as if it were <paramref name="now"/>.</summary>
    public static async Task RunNotificationRetriesAsync(this MySqlApiFactory factory, DateTimeOffset now)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<NotificationRetryService>().RunDueAsync(now);
    }
}
