using PayLink.Contracts.Payments;

namespace PayLink.Modules.Notifications.Domain;

/// <summary>US-8.01 message texts. RED STUB.</summary>
public static class NotificationTemplates
{
    public static NotificationMessage For(PaymentCompleted completed) => throw new NotImplementedException();

    public static NotificationMessage For(PaymentFailed failed) => throw new NotImplementedException();
}
