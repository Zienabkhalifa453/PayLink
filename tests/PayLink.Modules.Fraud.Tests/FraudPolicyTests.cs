using PayLink.Contracts.Accounts;
using PayLink.Modules.Fraud.Domain;

namespace PayLink.Modules.Fraud.Tests;

/// <summary>
/// FR-18 (single-payment and daily limits with a clear reason), FR-19 (velocity), FR-21 (manual block).
/// Limits are the brief's §2.6 numbers; decisions D-01, D-02, D-14 and D-37 settle the edge cases.
/// </summary>
public sealed class FraudPolicyTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 14, 10, 0, 0, TimeSpan.FromHours(2));

    private readonly FraudPolicy _policy = new(new FraudOptions
    {
        DailyLimits = { Basic = 5_000m, Verified = 30_000m },
        PaymentAmount = { Min = 5m, Max = 10_000m },
        Velocity = { MaxPayments = 5, WindowSeconds = 60, BlockMinutes = 10 },
    });

    /// <summary>Sara pays 350.00 + 2.50 from a basic account, nothing else going on.</summary>
    private static readonly FraudCheckContext _clean = new()
    {
        CustomerId = Guid.NewGuid(),
        VerificationLevel = VerificationLevel.Basic,
        Amount = 350.00m,
        Fee = 2.50m,
        Now = _now,
    };

    public static TheoryData<decimal, string?> GlobalAmountRange => new()
    {
        { 4.99m, "AMOUNT_BELOW_MINIMUM" },
        { 5.00m, null },
        { 10_000.00m, null },
        { 10_000.01m, "AMOUNT_ABOVE_MAXIMUM" },
    };

    [Fact]
    public void Clean_payment_passes()
    {
        Assert.True(_policy.Evaluate(_clean).IsSuccess);
    }

    [Fact]
    public void Account_blocked_by_support_is_rejected()
    {
        AssertRejected("ACCOUNT_BLOCKED", _clean with { AccountBlocked = true });
    }

    [Fact]
    public void Fifth_payment_within_60_seconds_passes()
    {
        Assert.True(_policy.Evaluate(_clean with { PaymentsInVelocityWindow = 4 }).IsSuccess);
    }

    [Fact]
    public void Sixth_payment_within_60_seconds_is_rejected()
    {
        AssertRejected("VELOCITY_LIMIT_REACHED", _clean with { PaymentsInVelocityWindow = 5 });
    }

    [Fact]
    public void Payments_are_rejected_while_a_velocity_block_is_active()
    {
        AssertRejected("VELOCITY_BLOCKED", _clean with { VelocityBlockedUntil = _now.AddMinutes(5) });
    }

    [Fact]
    public void Velocity_block_ends_exactly_at_its_end_time()
    {
        Assert.True(_policy.Evaluate(_clean with { VelocityBlockedUntil = _now }).IsSuccess);
    }

    [Theory]
    [MemberData(nameof(GlobalAmountRange))]
    public void Single_payment_must_be_between_5_and_10000_pounds(decimal amount, string? expectedError)
    {
        var context = _clean with { Amount = amount, VerificationLevel = VerificationLevel.Verified };

        if (expectedError is null)
        {
            Assert.True(_policy.Evaluate(context).IsSuccess);
        }
        else
        {
            AssertRejected(expectedError, context);
        }
    }

    [Fact]
    public void Biller_service_range_can_narrow_the_global_range()
    {
        AssertRejected("AMOUNT_BELOW_MINIMUM", _clean with { Amount = 9m, ServiceMinAmount = 10m });
        AssertRejected("AMOUNT_ABOVE_MAXIMUM", _clean with { Amount = 600m, ServiceMaxAmount = 500m });
    }

    [Fact]
    public void Biller_service_range_cannot_widen_the_global_range()
    {
        var verified = _clean with { VerificationLevel = VerificationLevel.Verified };

        AssertRejected("AMOUNT_BELOW_MINIMUM", verified with { Amount = 3m, ServiceMinAmount = 1m });
        AssertRejected("AMOUNT_ABOVE_MAXIMUM", verified with { Amount = 15_000m, ServiceMaxAmount = 20_000m });
    }

    [Fact]
    public void Basic_account_may_reach_exactly_5000_including_the_fee()
    {
        // 4,647.50 already spent + 350.00 + 2.50 fee = 5,000.00
        Assert.True(_policy.Evaluate(_clean with { SpentToday = 4_647.50m }).IsSuccess);
    }

    [Fact]
    public void Basic_account_is_rejected_one_piaster_above_5000()
    {
        AssertRejected("DAILY_LIMIT_EXCEEDED", _clean with { SpentToday = 4_647.51m });
    }

    [Fact]
    public void Fee_counts_toward_the_daily_limit()
    {
        // 4,650.00 + 350.00 = 5,000.00 without the fee, 5,002.50 with it (D-01)
        AssertRejected("DAILY_LIMIT_EXCEEDED", _clean with { SpentToday = 4_650.00m });
    }

    [Fact]
    public void Verified_account_has_a_30000_daily_limit()
    {
        var bigDay = _clean with { SpentToday = 25_000m, Amount = 4_997.50m };

        Assert.True(_policy.Evaluate(bigDay with { VerificationLevel = VerificationLevel.Verified }).IsSuccess);
        AssertRejected("DAILY_LIMIT_EXCEEDED", bigDay);
    }

    [Fact]
    public void Daily_limit_rejection_tells_the_customer_the_limit()
    {
        var result = _policy.Evaluate(_clean with { SpentToday = 4_900m });

        Assert.Contains("5,000", result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void First_failing_check_wins_in_the_order_block_velocity_amount_daily_limit()
    {
        var everythingWrong = _clean with
        {
            AccountBlocked = true,
            PaymentsInVelocityWindow = 5,
            Amount = 20_000m,
            SpentToday = 5_000m,
        };

        AssertRejected("ACCOUNT_BLOCKED", everythingWrong);
        AssertRejected("VELOCITY_LIMIT_REACHED", everythingWrong with { AccountBlocked = false });
        AssertRejected("AMOUNT_ABOVE_MAXIMUM", everythingWrong with { AccountBlocked = false, PaymentsInVelocityWindow = 0 });
    }

    private void AssertRejected(string expectedCode, FraudCheckContext context)
    {
        var result = _policy.Evaluate(context);

        Assert.True(result.IsFailure, $"Expected {expectedCode} but the payment passed.");
        Assert.Equal(expectedCode, result.Error.Code);
        Assert.False(string.IsNullOrWhiteSpace(result.Error.Message));
    }
}
