namespace PayLink.Modules.Notifications.Application;

/// <summary>Sends every message whose next attempt is due (D-38). RED STUB.</summary>
public sealed class NotificationRetryService
{
    public Task RunDueAsync(DateTimeOffset now, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
