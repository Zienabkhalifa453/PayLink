using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Notifications;
using PayLink.Modules.Notifications.Infrastructure;

namespace PayLink.Modules.Notifications.Application;

/// <summary><see cref="INotificationLog"/>: a payment's SMS and push messages, for support (US-9.01).</summary>
internal sealed class NotificationLog(NotificationsDbContext db) : INotificationLog
{
    public async Task<IReadOnlyList<NotificationRecord>> ForPaymentAsync(Guid paymentId, CancellationToken cancellationToken = default)
    {
        var messages = await db.Notifications.AsNoTracking()
            .Where(n => n.PaymentId == paymentId)
            .OrderBy(n => n.CreatedAt).ThenBy(n => n.Channel)
            .ToListAsync(cancellationToken);

        return messages.ConvertAll(n => new NotificationRecord(
            n.Channel.ToString().ToUpperInvariant(), n.Status.ToString(), n.Attempts, n.LastError, n.CreatedAt, n.DeliveredAt));
    }
}
