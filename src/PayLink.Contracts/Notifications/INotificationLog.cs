namespace PayLink.Contracts.Notifications;

/// <summary>Read-only view of the messages sent about a payment, for support (US-9.01). Implemented by the Notifications module.</summary>
public interface INotificationLog
{
    Task<IReadOnlyList<NotificationRecord>> ForPaymentAsync(Guid paymentId, CancellationToken cancellationToken = default);
}

/// <param name="Channel">SMS or PUSH.</param>
/// <param name="Status">e.g. Pending, Delivered, Undelivered.</param>
public sealed record NotificationRecord(string Channel, string Status, int Attempts, string? LastError, DateTimeOffset CreatedAt, DateTimeOffset? DeliveredAt);
