using PayLink.Contracts.Payments;
using PayLink.Modules.Payments.Domain;

namespace PayLink.Modules.Payments.Tests;

/// <summary>
/// ADR-004, transactional outbox: the PaymentCompleted / PaymentFailed event is saved as a row in the same
/// transaction as the payment's new state, and a relay sends it afterwards. A row that keeps failing is
/// parked, so it cannot hold up the events behind it.
/// </summary>
public sealed class OutboxMessageTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);

    private static readonly PaymentCompleted _completed = new(
        Guid.NewGuid(), "PL-20261216-ABC", Guid.NewGuid(), "electroco", 350.00m, 2.50m, 352.50m);

    [Fact]
    public void A_new_row_holds_the_event_and_is_not_sent_yet()
    {
        var row = OutboxMessage.From(_completed, _now);

        Assert.Equal(_completed.EventId, row.EventId);
        Assert.EndsWith("PaymentCompleted, PayLink.Contracts", row.Type, StringComparison.Ordinal);
        Assert.Equal(_completed.OccurredAt, row.OccurredAt);
        Assert.Equal(_now, row.CreatedAt);
        Assert.Null(row.PublishedAt);
        Assert.Equal(0, row.Attempts);
    }

    [Fact]
    public void The_row_gives_back_the_same_event()
    {
        var read = Assert.IsType<PaymentCompleted>(OutboxMessage.From(_completed, _now).Read());

        Assert.Equal(_completed, read);
    }

    [Fact]
    public void Sending_records_when()
    {
        var row = OutboxMessage.From(_completed, _now);

        row.MarkPublished(_now.AddSeconds(1));

        Assert.Equal(_now.AddSeconds(1), row.PublishedAt);
        Assert.Equal(1, row.Attempts);
        Assert.Null(row.LastError);
    }

    [Fact]
    public void A_failure_is_counted_and_kept_for_support()
    {
        var row = OutboxMessage.From(_completed, _now);

        row.RecordFailure("NotificationHandler failed");

        Assert.Null(row.PublishedAt);
        Assert.Equal(1, row.Attempts);
        Assert.Equal("NotificationHandler failed", row.LastError);
        Assert.False(row.IsParked(maxAttempts: 3));
    }

    [Fact]
    public void After_the_last_attempt_the_row_is_parked()
    {
        var row = OutboxMessage.From(_completed, _now);

        for (var i = 0; i < 3; i++)
        {
            row.RecordFailure("still failing");
        }

        Assert.True(row.IsParked(maxAttempts: 3));
    }

    [Fact]
    public void A_very_long_error_is_cut_to_fit_its_column()
    {
        var row = OutboxMessage.From(_completed, _now);

        row.RecordFailure(new string('x', 5000));

        Assert.Equal(OutboxMessage.MaxErrorLength, row.LastError!.Length);
    }
}
