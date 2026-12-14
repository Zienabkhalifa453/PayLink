using System.Globalization;

namespace PayLink.SharedKernel.Tests;

public sealed class MoneyTests
{
    [Theory]
    [InlineData("1.495", "1.50")] // midpoint goes up (HALF_UP, D-04)
    [InlineData("1.494", "1.49")]
    [InlineData("1.49985", "1.50")] // 1.5% of 99.99
    [InlineData("352.50", "352.50")]
    [InlineData("-1.495", "-1.50")] // away from zero, also for refunds and reversals
    public void Round_keeps_two_decimals_half_away_from_zero(string amount, string expected)
    {
        var rounded = Money.Round(decimal.Parse(amount, CultureInfo.InvariantCulture));

        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), rounded);
    }

    [Fact]
    public void Round_keeps_the_scale_of_two_for_display()
    {
        Assert.Equal("2.50", Money.Round(2.5m).ToString("F2", CultureInfo.InvariantCulture));
    }
}
