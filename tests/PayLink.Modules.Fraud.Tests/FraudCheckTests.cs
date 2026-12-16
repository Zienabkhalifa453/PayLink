using PayLink.Modules.Fraud.Application;
using PayLink.Modules.Fraud.Domain;

namespace PayLink.Modules.Fraud.Tests;

/// <summary>
/// D-01: "today" is the calendar day in Cairo, whatever the server's own time zone, and on every OS
/// (Windows finds Cairo by another name when globalization is invariant).
/// D-14: the velocity window is the last 60 seconds.
/// </summary>
public sealed class FraudCheckTests
{
    private static readonly FraudOptions _options = new()
    {
        DailyLimits = { Basic = 5_000m, Verified = 30_000m, TimeZone = "Africa/Cairo" },
        PaymentAmount = { Min = 5m, Max = 10_000m },
        Velocity = { MaxPayments = 5, WindowSeconds = 60, BlockMinutes = 10 },
    };

    private readonly FraudCheck _check = new(new FraudPolicy(_options), _options, new NoBlocks());

    public static TheoryData<string, string> CairoDays => new()
    {
        // Winter, UTC+2: 23:30 in Cairo is still the 15th; 00:30 is already the 16th.
        { "2026-12-15T21:30:00Z", "2026-12-14T22:00:00Z" },
        { "2026-12-15T22:30:00Z", "2026-12-15T22:00:00Z" },

        // Summer time, UTC+3 (Egypt brought it back in 2023).
        { "2026-07-01T12:00:00Z", "2026-06-30T21:00:00Z" },
    };

    [Theory]
    [MemberData(nameof(CairoDays))]
    public void Today_starts_at_midnight_in_Cairo(string now, string startOfDay)
    {
        var windows = _check.WindowsAt(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(DateTimeOffset.Parse(startOfDay, System.Globalization.CultureInfo.InvariantCulture), windows.StartOfDay);
    }

    [Fact]
    public void The_velocity_window_is_the_last_60_seconds()
    {
        var now = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

        Assert.Equal(now.AddSeconds(-60), _check.WindowsAt(now).VelocityWindowStart);
    }

    /// <summary>These tests only ask for the windows; no block is ever read.</summary>
    private sealed class NoBlocks : IVelocityBlocks
    {
        public Task<DateTimeOffset?> ActiveUntilAsync(Guid customerId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<DateTimeOffset?>(null);

        public Task BlockAsync(Guid customerId, DateTimeOffset until, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}
