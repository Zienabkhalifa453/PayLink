using System.Net;
using Microsoft.EntityFrameworkCore;
using PayLink.Api.IntegrationTests.Infrastructure;
using PayLink.Api.IntegrationTests.Notifications;
using PayLink.Contracts.Payments;
using PayLink.Modules.Payments.Domain;

namespace PayLink.Api.IntegrationTests.Payments;

/// <summary>
/// ADR-004, transactional outbox, against the real API and MySQL. The tests play the crashes the
/// in-memory queue could not survive: an event saved but never sent, and an event sent but not marked.
/// </summary>
[Collection(MySqlCollection.Name)]
public sealed class OutboxTests(MySqlApiFactory factory)
{
    [Fact]
    public async Task A_final_result_saves_its_event_and_the_relay_sends_it()
    {
        var (_, sara) = await factory.NewCustomerWithAsync(400m);
        var payment = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);

        var row = await factory.WaitForOutboxRowAsync(payment.PaymentId, r => r.PublishedAt is not null);

        Assert.EndsWith("PaymentCompleted, PayLink.Contracts", row.Type, StringComparison.Ordinal);
        Assert.Equal(1, row.Attempts);
        Assert.Equal(2, (await sara.WaitForNotificationsAsync(payment.PaymentId, all => all.Count == 2)).Count);
    }

    [Fact]
    public async Task An_event_saved_but_never_sent_is_sent_by_the_relay()
    {
        // As if the API stopped right after the commit: the row is there, nobody has sent it.
        var (customer, sara) = await factory.NewCustomerAsync();
        var paymentId = Guid.NewGuid();
        await factory.AddOutboxRowAsync(OutboxMessage.From(
            new PaymentFailed(paymentId, "PL-OUTBOX-LEFT", customer.Id, "electroco", 352.50m, "BILLER_REFUSED", "Test refusal."),
            DateTimeOffset.UtcNow));

        var sent = await sara.WaitForNotificationsAsync(paymentId, all => all.Count == 2);

        Assert.All(sent, n => Assert.Contains("Test refusal.", n.Text, StringComparison.Ordinal));
        Assert.NotNull((await factory.WaitForOutboxRowAsync(paymentId, r => r.PublishedAt is not null)).PublishedAt);
    }

    [Fact]
    public async Task An_event_sent_twice_still_gives_the_customer_one_sms()
    {
        // As if the API stopped after the handlers ran but before the row was marked: it is sent again.
        var (_, sara) = await factory.NewCustomerWithAsync(400m);
        var payment = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        var first = await factory.WaitForOutboxRowAsync(payment.PaymentId, r => r.PublishedAt is not null);
        await sara.WaitForNotificationsAsync(payment.PaymentId, all => all.Count == 2);

        await factory.WithPaymentsDbAsync(db => db.OutboxMessages
            .Where(m => m.Id == first.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.PublishedAt, (DateTimeOffset?)null)));
        var again = await factory.WaitForOutboxRowAsync(payment.PaymentId, r => r.PublishedAt is not null);

        Assert.Equal(2, again.Attempts);
        Assert.Equal(2, (await sara.NotificationsAsync(payment.PaymentId)).Count);
    }

    [Fact]
    public async Task A_row_that_cannot_be_read_does_not_hold_up_the_others()
    {
        var (customer, sara) = await factory.NewCustomerAsync();
        var broken = Guid.NewGuid();
        await factory.AddOutboxRowAsync(OutboxMessage.Raw(
            Guid.NewGuid(), "PayLink.Contracts.Payments.NoSuchEvent, PayLink.Contracts", $"{{\"paymentId\":\"{broken}\"}}", DateTimeOffset.UtcNow));
        var paymentId = Guid.NewGuid();
        await factory.AddOutboxRowAsync(OutboxMessage.From(
            new PaymentFailed(paymentId, "PL-OUTBOX-NEXT", customer.Id, "electroco", 10.00m, "BILLER_REFUSED", "Test refusal."),
            DateTimeOffset.UtcNow));

        await sara.WaitForNotificationsAsync(paymentId, all => all.Count == 2);
        var poison = await factory.WaitForOutboxRowAsync(broken, r => r.Attempts >= 1);

        Assert.Null(poison.PublishedAt);
        Assert.Contains("NoSuchEvent", poison.LastError, StringComparison.Ordinal);
    }
}

internal static class OutboxApi
{
    public static Task AddOutboxRowAsync(this MySqlApiFactory factory, OutboxMessage row) =>
        factory.WithPaymentsDbAsync(async db =>
        {
            db.OutboxMessages.Add(row);
            return await db.SaveChangesAsync();
        });

    /// <summary>Waits for the outbox row whose event mentions <paramref name="id"/> (a payment id) to look as expected.</summary>
    public static async Task<OutboxMessage> WaitForOutboxRowAsync(
        this MySqlApiFactory factory, Guid id, Func<OutboxMessage, bool> done, int seconds = 15)
    {
        var text = id.ToString();
        var deadline = DateTimeOffset.UtcNow.AddSeconds(seconds);
        while (true)
        {
            var row = await factory.WithPaymentsDbAsync(db => db.OutboxMessages.AsNoTracking()
                .Where(m => m.Payload.Contains(text))
                .OrderByDescending(m => m.Id)
                .FirstOrDefaultAsync());
            if (row is not null && done(row))
            {
                return row;
            }

            if (DateTimeOffset.UtcNow > deadline)
            {
                Assert.Fail(row is null
                    ? $"No outbox row mentions {id} after {seconds} s."
                    : $"The outbox row for {id} is still: sent {row.PublishedAt}, attempts {row.Attempts}, error {row.LastError}.");
            }

            await Task.Delay(200);
        }
    }
}
