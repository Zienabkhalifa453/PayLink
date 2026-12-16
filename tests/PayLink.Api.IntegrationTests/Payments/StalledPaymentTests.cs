using Microsoft.Extensions.DependencyInjection;
using PayLink.Api.IntegrationTests.Infrastructure;
using PayLink.Contracts.Accounts;
using PayLink.Modules.Accounts.Application;
using PayLink.Modules.Payments.Application;
using PayLink.Modules.Payments.Domain;
using PayLink.Modules.Payments.Infrastructure;

namespace PayLink.Api.IntegrationTests.Payments;

/// <summary>
/// A payment the API stopped working on before it reached the biller (the process stopped mid-request):
/// - still Initiated: it never reached the biller, so it is Rejected (PAYMENT_INTERRUPTED) and any hold is released;
/// - FundsHeld: the checks passed and the money is held, and FundsHeld cannot fail (D-09), so it is sent on.
/// The follow-up worker does this for payments untouched for Payments:StalledPaymentSeconds (120 s).
/// Each test builds the stuck payment directly in the database, as a crash would leave it.
/// </summary>
[Collection(MySqlCollection.Name)]
public sealed class StalledPaymentTests(MySqlApiFactory factory)
{
    private static DateTimeOffset Later => DateTimeOffset.UtcNow.AddMinutes(3);

    [Fact]
    public async Task An_interrupted_payment_with_a_hold_is_rejected_and_the_money_released()
    {
        var (sara, client) = await factory.NewCustomerWithAsync(500m);
        var stuck = await StuckAsync(sara.Id, hold: true, fundsHeld: false);
        Assert.Equal((147.50m, 352.50m), Balance(await client.BalanceAsync()));

        await factory.RecoverStalledAsync(Later);

        var payment = await client.GetPaymentAsync(stuck.Id);
        Assert.Equal((PaymentStatus.Rejected, "PAYMENT_INTERRUPTED"), (payment.Status, payment.FailureCode));
        Assert.Equal((500m, 0m), Balance(await client.BalanceAsync()));
        Assert.Null(factory.MockPayments.Find("electroco", stuck.Reference)); // Never sent.
    }

    [Fact]
    public async Task An_interrupted_payment_without_a_hold_is_rejected_and_no_money_moves()
    {
        var (sara, client) = await factory.NewCustomerWithAsync(500m);
        var stuck = await StuckAsync(sara.Id, hold: false, fundsHeld: false);

        await factory.RecoverStalledAsync(Later);

        Assert.Equal(PaymentStatus.Rejected, (await client.GetPaymentAsync(stuck.Id)).Status);
        Assert.Equal((500m, 0m), Balance(await client.BalanceAsync()));
    }

    [Fact]
    public async Task A_payment_stuck_with_the_money_held_is_sent_to_the_biller_once()
    {
        var (sara, client) = await factory.NewCustomerWithAsync(500m);
        var stuck = await StuckAsync(sara.Id, hold: true, fundsHeld: true);

        await factory.RecoverStalledAsync(Later);
        await factory.RecoverStalledAsync(Later); // A second round finds nothing left to do.

        var payment = await client.GetPaymentAsync(stuck.Id);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Equal(
            [PaymentStatus.Initiated, PaymentStatus.FundsHeld, PaymentStatus.SentToBiller, PaymentStatus.Completed],
            payment.History.Select(h => h.To));
        Assert.Equal((147.50m, 0m), Balance(await client.BalanceAsync()));
        Assert.NotNull(factory.MockPayments.Find("electroco", stuck.Reference));
    }

    [Fact]
    public async Task A_payment_still_within_the_grace_period_is_left_alone()
    {
        var (sara, client) = await factory.NewCustomerWithAsync(500m);
        var recent = await StuckAsync(sara.Id, hold: true, fundsHeld: false);

        await factory.RecoverStalledAsync(DateTimeOffset.UtcNow.AddSeconds(30));

        Assert.Equal(PaymentStatus.Initiated, (await client.GetPaymentAsync(recent.Id)).Status);
        Assert.Equal((147.50m, 352.50m), Balance(await client.BalanceAsync()));
    }

    private static (decimal Available, decimal Held) Balance(WalletBalance balance) => (balance.Available, balance.Held);

    /// <summary>An ElectroCo payment of 350.00 + 2.50 left where a crash would leave it.</summary>
    private async Task<Payment> StuckAsync(Guid customerId, bool hold, bool fundsHeld)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
        var now = DateTimeOffset.UtcNow;
        var payment = Payment.Initiate(
            new NewPayment(customerId, null, PaymentsApi.ElectroCo, "electroco", PaymentsApi.Meter, 350.00m, 2.50m), now);
        db.Payments.Add(payment);
        await db.SaveChangesAsync();

        if (hold)
        {
            var held = await scope.ServiceProvider.GetRequiredService<IWalletLedger>()
                .HoldAsync(new FundsHold(payment.Id, customerId, payment.Total, payment.Reference));
            Assert.True(held.IsSuccess);
        }

        if (fundsHeld)
        {
            payment.MarkFundsHeld(now);
            await db.SaveChangesAsync();
        }

        return payment;
    }
}

public static class StalledPaymentsApi
{
    /// <summary>One recovery round as if it were <paramref name="now"/>, as the follow-up worker runs it.</summary>
    public static async Task RecoverStalledAsync(this MySqlApiFactory factory, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(factory);
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PaymentService>().RecoverStalledAsync(now);
    }
}
