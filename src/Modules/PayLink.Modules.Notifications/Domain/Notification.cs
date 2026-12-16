namespace PayLink.Modules.Notifications.Domain;

/// <summary>
/// One message on one channel for one payment event (US-8.01). A failed send is retried
/// <see cref="RetryPolicy.MaxRetries"/> times with exponential backoff, then the message is
/// Undelivered (US-8.02, D-38). It never changes the payment: sending happens after the payment ended.
/// </summary>
public sealed class Notification
{
    private Notification()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>The PaymentCompleted / PaymentFailed event: with the channel, unique, so a repeated event sends nothing twice.</summary>
    public Guid EventId { get; private set; }

    public Guid PaymentId { get; private set; }

    public Guid CustomerId { get; private set; }

    public NotificationChannel Channel { get; private set; }

    /// <summary>The customer's phone number.</summary>
    public string Recipient { get; private set; } = "";

    public string Title { get; private set; } = "";

    public string Text { get; private set; } = "";

    public NotificationStatus Status { get; private set; }

    /// <summary>Sends tried so far, the first one included.</summary>
    public int Attempts { get; private set; }

    /// <summary>When to try again; null once Delivered or Undelivered.</summary>
    public DateTimeOffset? NextAttemptAt { get; private set; }

    /// <summary>What the provider said the last time it failed: support sees it (US-8.02 AC3).</summary>
    public string? LastError { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? DeliveredAt { get; private set; }

    /// <summary>A Pending message, due at once.</summary>
    public static Notification Create(
        Guid eventId, Guid paymentId, Guid customerId, NotificationChannel channel, string recipient, string title, string text, DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(),
            EventId = eventId,
            PaymentId = paymentId,
            CustomerId = customerId,
            Channel = channel,
            Recipient = recipient,
            Title = title,
            Text = text,
            Status = NotificationStatus.Pending,
            NextAttemptAt = now,
            CreatedAt = now,
        };

    public bool IsDueAt(DateTimeOffset now) => Status == NotificationStatus.Pending && NextAttemptAt <= now;

    public void RecordDelivered(DateTimeOffset now)
    {
        Attempts++;
        Status = NotificationStatus.Delivered;
        DeliveredAt = now;
        NextAttemptAt = null;
    }

    /// <summary>Waits BackoffBaseSeconds × 2^(retry − 1) before retry 1, 2, 3...; Undelivered when no retry is left.</summary>
    public void RecordFailure(string error, DateTimeOffset now, RetryPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        Attempts++;
        LastError = error.Length > 500 ? error[..500] : error;

        if (Attempts > policy.MaxRetries)
        {
            Status = NotificationStatus.Undelivered;
            NextAttemptAt = null;
            return;
        }

        NextAttemptAt = now.AddSeconds(policy.BackoffBaseSeconds * Math.Pow(2, Attempts - 1));
    }
}
