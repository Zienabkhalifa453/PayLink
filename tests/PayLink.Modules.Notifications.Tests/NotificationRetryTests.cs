using PayLink.Modules.Notifications.Domain;

namespace PayLink.Modules.Notifications.Tests;

/// <summary>
/// US-8.02, D-38, hard case #5: a message that fails is retried notifications.retry.max_retries (3) times after
/// the first attempt, 4 attempts in total, with exponential backoff from notifications.retry.backoff_base_seconds
/// (30 s: 30, 60, 120). After the 4th failure it is UNDELIVERED. The payment is never touched.
/// </summary>
public sealed class NotificationRetryTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);
    private static readonly RetryPolicy _policy = new(MaxRetries: 3, BackoffBaseSeconds: 30);

    private static Notification NewSms() => Notification.Create(
        eventId: Guid.NewGuid(),
        paymentId: Guid.NewGuid(),
        customerId: Guid.NewGuid(),
        channel: NotificationChannel.Sms,
        recipient: "01012345678",
        title: "Payment complete",
        text: "PayLink: your payment is complete.",
        now: _now);

    [Fact]
    public void A_new_message_is_pending_and_due_at_once()
    {
        var sms = NewSms();

        Assert.Equal(NotificationStatus.Pending, sms.Status);
        Assert.Equal(0, sms.Attempts);
        Assert.True(sms.IsDueAt(_now));
    }

    [Fact]
    public void The_first_failure_is_retried_after_30_seconds()
    {
        var sms = NewSms();

        sms.RecordFailure("SMS provider answered 503", _now, _policy);

        Assert.Equal(NotificationStatus.Pending, sms.Status);
        Assert.Equal(1, sms.Attempts);
        Assert.Equal(_now.AddSeconds(30), sms.NextAttemptAt);
        Assert.Equal("SMS provider answered 503", sms.LastError);
        Assert.False(sms.IsDueAt(_now.AddSeconds(29)));
    }

    [Fact]
    public void Each_retry_waits_twice_as_long_as_the_one_before()
    {
        var sms = NewSms();
        var waits = new List<TimeSpan>();
        var now = _now;
        for (var i = 0; i < 3; i++)
        {
            sms.RecordFailure("down", now, _policy);
            waits.Add(sms.NextAttemptAt!.Value - now);
            now = sms.NextAttemptAt.Value;
        }

        Assert.Equal([TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(120)], waits);
    }

    [Fact]
    public void After_the_fourth_failed_attempt_the_message_is_undelivered()
    {
        var sms = NewSms();

        for (var i = 0; i < 4; i++)
        {
            sms.RecordFailure("down", _now.AddMinutes(i), _policy);
        }

        Assert.Equal(NotificationStatus.Undelivered, sms.Status);
        Assert.Equal(4, sms.Attempts);
        Assert.Null(sms.NextAttemptAt);
        Assert.False(sms.IsDueAt(_now.AddDays(1)));
    }

    [Fact]
    public void A_retry_that_works_is_delivered_and_keeps_its_attempt_count()
    {
        // US-8.02 AC2.
        var sms = NewSms();
        sms.RecordFailure("down", _now, _policy);

        sms.RecordDelivered(_now.AddSeconds(30));

        Assert.Equal(NotificationStatus.Delivered, sms.Status);
        Assert.Equal(2, sms.Attempts);
        Assert.Equal(_now.AddSeconds(30), sms.DeliveredAt);
        Assert.Null(sms.NextAttemptAt);
    }

    [Fact]
    public void A_delivered_message_is_never_sent_again()
    {
        var sms = NewSms();
        sms.RecordDelivered(_now);

        Assert.False(sms.IsDueAt(_now.AddDays(1)));
    }

    [Fact]
    public void More_retries_in_the_settings_mean_more_attempts()
    {
        // FR-24: the number comes from configuration, not code.
        var sms = NewSms();
        var patient = new RetryPolicy(MaxRetries: 5, BackoffBaseSeconds: 30);

        for (var i = 0; i < 5; i++)
        {
            sms.RecordFailure("down", _now.AddMinutes(i), patient);
        }

        Assert.Equal(NotificationStatus.Pending, sms.Status);
    }
}
