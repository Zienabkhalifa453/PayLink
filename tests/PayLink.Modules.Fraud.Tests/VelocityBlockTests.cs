using PayLink.Contracts.Accounts;
using PayLink.Contracts.Fraud;
using PayLink.Modules.Fraud.Application;
using PayLink.Modules.Fraud.Domain;

namespace PayLink.Modules.Fraud.Tests;

/// <summary>
/// US-6.02, D-14: the 6th payment in 60 seconds is refused AND sets a VELOCITY block for
/// fraud.velocity.block_minutes (10). While the block lasts, every payment is refused, even with an empty
/// window; when it ends, payments are allowed again. The block is the Fraud module's, separate from the
/// MANUAL block of support (US-6.03 AC3).
/// </summary>
public sealed class VelocityBlockTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid _sara = Guid.Parse("5a7a0000-0000-4000-8000-000000000001");
    private static readonly Guid _omar = Guid.Parse("0a7a0000-0000-4000-8000-000000000002");

    private static readonly FraudOptions _options = new()
    {
        DailyLimits = { Basic = 5_000m, Verified = 30_000m, TimeZone = "Africa/Cairo" },
        PaymentAmount = { Min = 5m, Max = 10_000m },
        Velocity = { MaxPayments = 5, WindowSeconds = 60, BlockMinutes = 10 },
    };

    private readonly InMemoryVelocityBlocks _blocks = new();
    private readonly FraudCheck _check;

    public VelocityBlockTests()
    {
        _check = new FraudCheck(new FraudPolicy(_options), _options, _blocks);
    }

    private static FraudCheckRequest Payment(Guid customer, int paymentsInWindow, DateTimeOffset? now = null) => new()
    {
        CustomerId = customer,
        VerificationLevel = VerificationLevel.Basic,
        Amount = 350m,
        Fee = 2.50m,
        PaymentsInVelocityWindow = paymentsInWindow,
        Now = now ?? _now,
    };

    [Fact]
    public async Task The_sixth_payment_in_the_window_sets_a_ten_minute_block()
    {
        var result = await _check.CheckAsync(Payment(_sara, paymentsInWindow: 5), CancellationToken.None);

        Assert.Equal("VELOCITY_BLOCKED", result.Error.Code);
        Assert.Equal(_now.AddMinutes(10), await _blocks.ActiveUntilAsync(_sara, _now, CancellationToken.None));
    }

    [Fact]
    public async Task Five_payments_in_the_window_set_no_block()
    {
        var result = await _check.CheckAsync(Payment(_sara, paymentsInWindow: 4), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Null(await _blocks.ActiveUntilAsync(_sara, _now, CancellationToken.None));
    }

    [Fact]
    public async Task An_active_block_refuses_a_payment_even_when_the_window_is_empty()
    {
        await _blocks.BlockAsync(_sara, _now.AddMinutes(5), _now.AddMinutes(-5), CancellationToken.None);

        var result = await _check.CheckAsync(Payment(_sara, paymentsInWindow: 0), CancellationToken.None);

        Assert.Equal("VELOCITY_BLOCKED", result.Error.Code);
    }

    [Fact]
    public async Task A_refusal_during_a_block_does_not_make_the_block_longer()
    {
        await _blocks.BlockAsync(_sara, _now.AddMinutes(5), _now.AddMinutes(-5), CancellationToken.None);

        await _check.CheckAsync(Payment(_sara, paymentsInWindow: 6), CancellationToken.None);

        Assert.Equal(_now.AddMinutes(5), await _blocks.ActiveUntilAsync(_sara, _now, CancellationToken.None));
        Assert.Equal(1, _blocks.Count);
    }

    [Fact]
    public async Task Payments_are_allowed_again_when_the_block_ends()
    {
        await _blocks.BlockAsync(_sara, _now, _now.AddMinutes(-10), CancellationToken.None);

        var result = await _check.CheckAsync(Payment(_sara, paymentsInWindow: 0), CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task A_block_stops_only_the_customer_who_has_it()
    {
        await _check.CheckAsync(Payment(_sara, paymentsInWindow: 5), CancellationToken.None);

        var omar = await _check.CheckAsync(Payment(_omar, paymentsInWindow: 0), CancellationToken.None);

        Assert.True(omar.IsSuccess);
    }

    [Fact]
    public async Task A_manually_blocked_customer_gets_no_velocity_block_too()
    {
        // D-37: the manual block is the first link, so the velocity rule is never reached.
        var result = await _check.CheckAsync(Payment(_sara, paymentsInWindow: 5) with { AccountBlocked = true }, CancellationToken.None);

        Assert.Equal("ACCOUNT_BLOCKED", result.Error.Code);
        Assert.Null(await _blocks.ActiveUntilAsync(_sara, _now, CancellationToken.None));
    }

    /// <summary>The block store without a database.</summary>
    private sealed class InMemoryVelocityBlocks : IVelocityBlocks
    {
        private readonly List<(Guid Customer, DateTimeOffset Until)> _blocks = [];

        public int Count => _blocks.Count;

        public Task<DateTimeOffset?> ActiveUntilAsync(Guid customerId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(_blocks
                .Where(b => b.Customer == customerId && b.Until > now)
                .Select(b => (DateTimeOffset?)b.Until)
                .Max());

        public Task BlockAsync(Guid customerId, DateTimeOffset until, DateTimeOffset now, CancellationToken cancellationToken)
        {
            _blocks.Add((customerId, until));
            return Task.CompletedTask;
        }
    }
}
