using Microsoft.Extensions.Options;
using PayLink.Modules.Notifications.Domain;

namespace PayLink.Modules.Notifications.Application;

/// <summary>One send attempt: the result goes on the message (Delivered, or a failure with the next retry time).</summary>
internal sealed class NotificationSender(INotificationProvider provider, IOptionsSnapshot<NotificationsOptions> options)
{
    public async Task AttemptAsync(Notification notification, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            await provider.SendAsync(notification, cancellationToken);
            notification.RecordDelivered(now);
        }
        catch (NotificationProviderException ex)
        {
            // Hard case #5: an SMS provider that is down only delays the SMS; the payment is already final.
            notification.RecordFailure(ex.Message, now, options.Value.RetryPolicy);
        }
    }
}
