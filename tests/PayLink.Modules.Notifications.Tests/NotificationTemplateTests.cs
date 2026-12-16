using PayLink.Contracts.Payments;
using PayLink.Modules.Notifications.Domain;

namespace PayLink.Modules.Notifications.Tests;

/// <summary>US-8.01: what the customer reads on the SMS and the push message.</summary>
public sealed class NotificationTemplateTests
{
    private static readonly Guid _payment = Guid.NewGuid();
    private static readonly Guid _sara = Guid.NewGuid();

    [Fact]
    public void A_completed_payment_names_the_reference_the_biller_and_the_total()
    {
        // AC1: "with the reference, biller and 352.50".
        var message = NotificationTemplates.For(
            new PaymentCompleted(_payment, "PL-20261124-ABC123", _sara, "electroco", 350.00m, 2.50m, 352.50m));

        Assert.Equal("Payment complete", message.Title);
        Assert.Contains("PL-20261124-ABC123", message.Text, StringComparison.Ordinal);
        Assert.Contains("ElectroCo", message.Text, StringComparison.Ordinal);
        Assert.Contains("352.50", message.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_failed_payment_gives_the_reason_and_says_the_money_came_back()
    {
        // AC2: "a clear reason and confirmation that the money was returned".
        var message = NotificationTemplates.For(new PaymentFailed(
            _payment, "PL-20261124-DEF456", _sara, "aquaco", 202.50m, "ACCOUNT_CLOSED", "Your water account is closed."));

        Assert.Equal("Payment failed", message.Title);
        Assert.Contains("PL-20261124-DEF456", message.Text, StringComparison.Ordinal);
        Assert.Contains("Your water account is closed.", message.Text, StringComparison.Ordinal);
        Assert.Contains("202.50 was returned to your wallet", message.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("electroco", "ElectroCo")]
    [InlineData("AQUACO", "AquaCo")]
    [InlineData("topupnet", "TopUpNet")]
    [InlineData("netlink", "NETLINK")]
    public void Billers_are_named_the_way_customers_know_them(string code, string name)
    {
        var message = NotificationTemplates.For(new PaymentCompleted(_payment, "PL-1", _sara, code, 10m, 1m, 11m));

        Assert.Contains(name, message.Text, StringComparison.Ordinal);
    }
}
