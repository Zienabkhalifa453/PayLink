namespace PayLink.Modules.Notifications.Domain;

/// <summary>One message on one channel for one payment event. RED STUB: behaviour not written yet.</summary>
public sealed class Notification
{
    private Notification()
    {
    }

    public Guid Id { get; private set; }

    public Guid EventId { get; private set; }

    public Guid PaymentId { get; private set; }

    public Guid CustomerId { get; private set; }

    public NotificationChannel Channel { get; private set; }

    public string Recipient { get; private set; } = "";

    public string Title { get; private set; } = "";

    public string Text { get; private set; } = "";

    public NotificationStatus Status { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset? NextAttemptAt { get; private set; }

    public string? LastError { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? DeliveredAt { get; private set; }

    public static Notification Create(
        Guid eventId, Guid paymentId, Guid customerId, NotificationChannel channel, string recipient, string title, string text, DateTimeOffset now) =>
        new();

    public bool IsDueAt(DateTimeOffset now) => throw new NotImplementedException();

    public void RecordDelivered(DateTimeOffset now) => throw new NotImplementedException();

    public void RecordFailure(string error, DateTimeOffset now, RetryPolicy policy) => throw new NotImplementedException();
}
