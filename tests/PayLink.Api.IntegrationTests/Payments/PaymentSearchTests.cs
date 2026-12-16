using System.Net;
using System.Net.Http.Json;
using PayLink.Api.IntegrationTests.Infrastructure;
using PayLink.Api.IntegrationTests.Notifications;
using PayLink.Modules.Payments.Domain;

namespace PayLink.Api.IntegrationTests.Payments;

/// <summary>
/// US-9.01 (FR-20): support finds a payment by its PayLink or biller reference and sees, in one place, every
/// state change with who made it, the payment's ledger entries and its SMS/push messages.
/// </summary>
[Collection(MySqlCollection.Name)]
public sealed class PaymentSearchTests(MySqlApiFactory factory)
{
    [Fact]
    public async Task Support_sees_every_transition_the_ledger_entries_and_the_messages()
    {
        // AC1: Initiated -> FundsHeld -> SentToBiller -> Unknown -> Completed (meter 913, settled by a status inquiry).
        var (sara, client) = await factory.NewCustomerWithAsync(400m);
        var pending = await client.PayExpectingAsync((await client.QuoteElectricityAsync("01234567913")).QuoteId, HttpStatusCode.Accepted);
        await factory.RunFollowUpsAsync(DateTimeOffset.UtcNow.AddMinutes(2));
        await client.WaitForNotificationsAsync(pending.PaymentId, all => all.Count == 2);

        var found = await (await factory.LoginAsSupportAsync()).SearchPaymentAsync(pending.Reference);

        Assert.Equal(pending.PaymentId, found.Payment.PaymentId);
        Assert.Equal(
            ["Initiated", "FundsHeld", "SentToBiller", "Unknown", "Completed"],
            found.Events.Select(e => e.To));
        Assert.Equal(("CUSTOMER", sara.Id), (found.Events[0].Actor, found.Events[0].ActorId));
        Assert.All(found.Events.Skip(1), e => Assert.Equal("SYSTEM", e.Actor));
        Assert.True(found.Events.Zip(found.Events.Skip(1)).All(pair => pair.First.At <= pair.Second.At));
        Assert.Contains(found.LedgerEntries, e => e.Type == "HOLD" && e.Amount == 352.50m);
        Assert.Contains(found.LedgerEntries, e => e.Type == "FEE_INCOME" && e.Amount == 2.50m);
        Assert.All(found.LedgerEntries, e => Assert.Equal(pending.Reference, e.Reference));
        Assert.Equal(["PUSH", "SMS"], found.Notifications.Select(n => n.Channel).Order());
        Assert.Contains(found.BillerAnswers, a => a.Source == "StatusQuery");
    }

    [Fact]
    public async Task The_biller_reference_finds_the_same_payment()
    {
        // AC2.
        var (_, client) = await factory.NewCustomerWithAsync(400m);
        var paid = await client.PayExpectingAsync((await client.QuoteElectricityAsync()).QuoteId, HttpStatusCode.OK);
        var billerReference = (await client.GetPaymentAsync(paid.PaymentId)).BillerReference!;

        var found = await (await factory.LoginAsSupportAsync()).SearchPaymentAsync(billerReference);

        Assert.Equal((paid.PaymentId, billerReference), (found.Payment.PaymentId, found.Payment.BillerReference));
    }

    [Fact]
    public async Task A_rejected_payment_is_found_with_its_reason()
    {
        // AC3.
        var (_, client) = await factory.NewCustomerWithAsync(100m);
        var rejected = await client.PayExpectingAsync((await client.QuoteElectricityAsync()).QuoteId, HttpStatusCode.UnprocessableEntity);

        var found = await (await factory.LoginAsSupportAsync()).SearchPaymentAsync(rejected.Reference);

        Assert.Equal((PaymentStatus.Rejected, "INSUFFICIENT_FUNDS"), (found.Payment.Status, found.Payment.FailureCode));
        Assert.Empty(found.LedgerEntries); // A failed hold moves no money.
    }

    [Fact]
    public async Task An_unknown_reference_is_not_found_and_customers_cannot_search()
    {
        // AC4.
        var support = await factory.LoginAsSupportAsync();
        var (_, customer) = await factory.NewCustomerAsync();

        await (await support.SearchAsync("PL-20990101-NOSUCHREF0")).ShouldFailWithAsync(HttpStatusCode.NotFound, "PAYMENT_NOT_FOUND");
        await (await customer.SearchAsync("PL-20990101-NOSUCHREF0")).ShouldFailWithAsync(HttpStatusCode.Forbidden, "FORBIDDEN");
    }
}

public sealed record PaymentCaseView(
    PaymentSearchPaymentView Payment,
    List<PaymentEventView> Events,
    List<PaymentLedgerEntryView> LedgerEntries,
    List<PaymentNotificationView> Notifications,
    List<BillerAnswerView> BillerAnswers);

public sealed record PaymentSearchPaymentView(Guid PaymentId, string Reference, PaymentStatus Status, string? FailureCode, string? BillerReference);

/// <param name="Actor">CUSTOMER or AGENT for the request that started the payment; SYSTEM for the rest.</param>
public sealed record PaymentEventView(string? From, string To, string Actor, Guid? ActorId, DateTimeOffset At, string? Reason);

public sealed record PaymentLedgerEntryView(Guid? WalletOwnerId, string Type, string Bucket, decimal Amount, string Reference, DateTimeOffset At);

public sealed record PaymentNotificationView(string Channel, string Status, int Attempts, string? LastError, DateTimeOffset CreatedAt);

public sealed record BillerAnswerView(string Source, string Kind, string Effect, DateTimeOffset ReceivedAt);

public static class PaymentSearchApi
{
    public static Task<HttpResponseMessage> SearchAsync(this HttpClient client, string reference) =>
        client.GetAsync(new Uri($"/api/payments/search?reference={Uri.EscapeDataString(reference)}", UriKind.Relative));

    public static async Task<PaymentCaseView> SearchPaymentAsync(this HttpClient staff, string reference)
    {
        var response = await staff.SearchAsync(reference);
        await response.ShouldBeAsync(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<PaymentCaseView>(TestApi.Json))!;
    }
}
