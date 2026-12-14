using Microsoft.Extensions.DependencyInjection;
using PayLink.Api.IntegrationTests.Infrastructure;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Catalog;
using PayLink.Contracts.Fees;
using PayLink.Modules.Fraud.Domain;

namespace PayLink.Api.IntegrationTests;

/// <summary>
/// The numbers of §2.6 come from appsettings.json, not code (FR-24): these tests read them
/// through the services the API really uses.
/// </summary>
public sealed class ConfigurationTests(ApiWithoutDatabaseFactory factory) : IClassFixture<ApiWithoutDatabaseFactory>
{
    [Theory]
    [InlineData("electroco", BillerCategory.Electricity, "350.00", "2.50")]
    [InlineData("aquaco", BillerCategory.Water, "120.00", "2.50")]
    [InlineData("topupnet", BillerCategory.Mobile, "100.00", "1.50")]
    [InlineData("topupnet", BillerCategory.Mobile, "50.00", "1.00")]
    [InlineData("netco", BillerCategory.Internet, "200.00", "2.00")]
    [InlineData("netco", BillerCategory.Internet, "200.01", "4.00")]
    public void Fee_rules_come_from_configuration(string biller, BillerCategory category, string amount, string fee)
    {
        using var scope = factory.Services.CreateScope();
        var fees = scope.ServiceProvider.GetRequiredService<IFeeCalculator>();

        Assert.Equal(Parse(fee), fees.CalculateFee(biller, category, Parse(amount)).Fee);
    }

    [Fact]
    public void Agent_commission_rate_comes_from_configuration()
    {
        using var scope = factory.Services.CreateScope();

        Assert.Equal(1.00m, scope.ServiceProvider.GetRequiredService<IFeeCalculator>().CalculateCommission(2.50m));
    }

    [Fact]
    public void Daily_limits_come_from_configuration()
    {
        using var scope = factory.Services.CreateScope();
        var policy = scope.ServiceProvider.GetRequiredService<FraudPolicy>();
        var basicAtTheLimit = new FraudCheckContext
        {
            CustomerId = Guid.NewGuid(),
            VerificationLevel = VerificationLevel.Basic,
            Amount = 350m,
            Fee = 2.50m,
            SpentToday = 4_647.50m,
            Now = DateTimeOffset.UtcNow,
        };

        Assert.True(policy.Evaluate(basicAtTheLimit).IsSuccess);
        Assert.Equal("DAILY_LIMIT_EXCEEDED", policy.Evaluate(basicAtTheLimit with { SpentToday = 4_647.51m }).Error.Code);
    }

    private static decimal Parse(string value) => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
}
