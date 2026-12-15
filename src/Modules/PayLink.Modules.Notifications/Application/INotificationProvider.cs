using PayLink.Modules.Notifications.Domain;

namespace PayLink.Modules.Notifications.Application;

/// <summary>Hands one message to the SMS or push provider.</summary>
internal interface INotificationProvider
{
    /// <summary>Returns when the provider accepted the message; throws <see cref="NotificationProviderException"/> when it did not.</summary>
    Task SendAsync(Notification notification, CancellationToken cancellationToken);
}

/// <summary>The provider refused the message, answered with an error, or did not answer.</summary>
internal sealed class NotificationProviderException(string message, Exception? inner = null) : Exception(message, inner);
