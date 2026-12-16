using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Notifications.Domain;
using PayLink.Modules.Notifications.Infrastructure;

namespace PayLink.Modules.Notifications.Application;

/// <summary>
/// One retry round (US-8.02, D-38): sends every Pending message whose next attempt is due at <c>now</c>.
/// Run by <see cref="NotificationRetryWorker"/>; the tests run it themselves with a chosen time.
/// </summary>
public sealed class NotificationRetryService
{
    private const int BatchSize = 100;

    private readonly NotificationsDbContext _db;
    private readonly NotificationSender _sender;

    internal NotificationRetryService(NotificationsDbContext db, NotificationSender sender)
    {
        _db = db;
        _sender = sender;
    }

    public async Task RunDueAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var due = await _db.Notifications
            .Where(n => n.Status == NotificationStatus.Pending && n.NextAttemptAt <= now)
            .OrderBy(n => n.NextAttemptAt)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var notification in due)
        {
            await _sender.AttemptAsync(notification, now, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
        }
    }
}
