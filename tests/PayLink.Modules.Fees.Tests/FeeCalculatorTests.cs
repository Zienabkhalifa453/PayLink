using Microsoft.Extensions.Time.Testing;
using PayLink.Contracts.Catalog;
using PayLink.Modules.Fees.Application;

namespace PayLink.Modules.Fees.Tests;

/// <summary>
/// FR-16: fees follow §2.6, including the promotion period. Boundaries and rounding follow D-04,
/// commission follows D-05. The options below are the brief's numbers.
/// </summary>
public sealed class FeeCalculatorTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 14, 10, 0, 0, TimeSpan.FromHours(2));

    private readonly FakeTimeProvider _clock = new(_now);

    public static TheoryData<decimal, decimal> MobileFees => new()
    {
        { 100m, 1.50m },     // 1.5%
        { 1000m, 15.00m },
        { 99.99m, 1.50m },   // 1.49985 rounds half up to 1.50
        { 50m, 1.00m },      // 0.75 is below the 1 EGP minimum
        { 66.67m, 1.00m },   // 1.00005 rounds to 1.00
    };

    public static TheoryData<decimal, decimal> InternetFees => new()
    {
        { 5m, 2m },
        { 150m, 2m },
        { 200.00m, 2m },     // "up to 200" includes 200.00 (D-04)
        { 200.01m, 4m },
        { 10000m, 4m },
    };

    public static TheoryData<decimal, decimal> Commissions => new()
    {
        { 2.50m, 1.00m },    // 40% of the electricity fee
        { 1.50m, 0.60m },
        { 4.00m, 1.60m },
        { 1.04m, 0.42m },    // 0.416 rounds to 0.42
        { 0m, 0m },          // 0-fee promotion pays no commission (D-05)
    };

    [Fact]
    public void Electricity_bill_from_the_brief_costs_352_50_in_total()
    {
        var quote = Calculator().CalculateFee("electroco", BillerCategory.Electricity, 350.00m);

        Assert.Equal(350.00m, quote.Amount);
        Assert.Equal(2.50m, quote.Fee);
        Assert.Equal(352.50m, quote.Total);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(120)]
    [InlineData(10000)]
    public void Water_fee_is_fixed_whatever_the_amount(int amount)
    {
        var quote = Calculator().CalculateFee("aquaco", BillerCategory.Water, amount);

        Assert.Equal(2.50m, quote.Fee);
    }

    [Theory]
    [MemberData(nameof(MobileFees))]
    public void Mobile_fee_is_1_5_percent_with_a_minimum_of_1_pound(decimal amount, decimal expectedFee)
    {
        var quote = Calculator().CalculateFee("topupnet", BillerCategory.Mobile, amount);

        Assert.Equal(expectedFee, quote.Fee);
    }

    [Theory]
    [MemberData(nameof(InternetFees))]
    public void Internet_fee_is_2_pounds_up_to_200_and_4_above(decimal amount, decimal expectedFee)
    {
        var quote = Calculator().CalculateFee("netco", BillerCategory.Internet, amount);

        Assert.Equal(expectedFee, quote.Fee);
    }

    [Fact]
    public void Promoted_biller_pays_no_fee_during_the_promotion()
    {
        var calculator = Calculator(ElectroCoPromotion(start: _now.AddDays(-1), end: _now.AddDays(1)));

        var quote = calculator.CalculateFee("electroco", BillerCategory.Electricity, 350.00m);

        Assert.Equal(0m, quote.Fee);
        Assert.Equal(350.00m, quote.Total);
    }

    [Fact]
    public void Promotion_starts_exactly_at_its_start_time()
    {
        var calculator = Calculator(ElectroCoPromotion(start: _now, end: _now.AddDays(7)));

        Assert.Equal(0m, calculator.CalculateFee("electroco", BillerCategory.Electricity, 350m).Fee);
    }

    [Fact]
    public void Promotion_is_over_exactly_at_its_end_time()
    {
        var calculator = Calculator(ElectroCoPromotion(start: _now.AddDays(-7), end: _now));

        Assert.Equal(2.50m, calculator.CalculateFee("electroco", BillerCategory.Electricity, 350m).Fee);
    }

    [Fact]
    public void Promotion_has_no_effect_before_it_starts()
    {
        var calculator = Calculator(ElectroCoPromotion(start: _now.AddDays(1), end: _now.AddDays(7)));

        Assert.Equal(2.50m, calculator.CalculateFee("electroco", BillerCategory.Electricity, 350m).Fee);
    }

    [Fact]
    public void Promotion_applies_to_its_chosen_biller_only()
    {
        var calculator = Calculator(ElectroCoPromotion(start: _now.AddDays(-1), end: _now.AddDays(1)));

        Assert.Equal(2.50m, calculator.CalculateFee("aquaco", BillerCategory.Water, 120m).Fee);
    }

    [Fact]
    public void Promotion_follows_the_clock_so_it_ends_without_a_restart()
    {
        var calculator = Calculator(ElectroCoPromotion(start: _now.AddDays(-1), end: _now.AddHours(1)));
        Assert.Equal(0m, calculator.CalculateFee("electroco", BillerCategory.Electricity, 350m).Fee);

        _clock.Advance(TimeSpan.FromHours(1));

        Assert.Equal(2.50m, calculator.CalculateFee("electroco", BillerCategory.Electricity, 350m).Fee);
    }

    [Theory]
    [MemberData(nameof(Commissions))]
    public void Agent_commission_is_40_percent_of_the_fee_charged(decimal fee, decimal expectedCommission)
    {
        Assert.Equal(expectedCommission, Calculator().CalculateCommission(fee));
    }

    [Fact]
    public void A_category_without_a_fee_rule_is_a_configuration_error()
    {
        var options = BriefRules();
        options.Categories.Remove(BillerCategory.Internet);

        var error = Assert.Throws<InvalidOperationException>(
            () => new FeeCalculator(options, _clock).CalculateFee("netco", BillerCategory.Internet, 100m));

        Assert.Contains("Internet", error.Message, StringComparison.Ordinal);
    }

    private FeeCalculator Calculator(PromotionOptions? promotion = null) =>
        new(BriefRules(promotion), _clock);

    private static PromotionOptions ElectroCoPromotion(DateTimeOffset start, DateTimeOffset end) =>
        new() { BillerCode = "electroco", Start = start, End = end };

    /// <summary>The fee rules of §2.6, as they appear in appsettings.json.</summary>
    private static FeesOptions BriefRules(PromotionOptions? promotion = null) => new()
    {
        Categories =
        {
            [BillerCategory.Electricity] = new() { Type = FeeRuleType.Fixed, Amount = 2.50m },
            [BillerCategory.Water] = new() { Type = FeeRuleType.Fixed, Amount = 2.50m },
            [BillerCategory.Mobile] = new() { Type = FeeRuleType.Percentage, Rate = 0.015m, Minimum = 1.00m },
            [BillerCategory.Internet] = new()
            {
                Type = FeeRuleType.Tiered,
                Tiers = { new() { UpTo = 200m, Fee = 2m }, new() { Fee = 4m } },
            },
        },
        Promotion = promotion,
        AgentCommissionRate = 0.40m,
    };
}
