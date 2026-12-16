using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Payments;
using PayLink.Modules.Notifications.Domain;
using PayLink.Modules.Notifications.Infrastructure;
using PayLink.SharedKernel.Messaging;

namespace PayLink.Modules.Notifications.Application;

/// <summary>
/// US-8.01, D-15: an SMS and a push message after a payment is Completed or Failed (money returned).
/// Runs when the outbox relay (ADR-004) delivers the event, after the payment's transaction, so a slow or broken
/// provider never holds up or changes a payment. The same event twice sends nothing new.
/// </summary>
internal sealed partial class PaymentNotificationHandler(
    NotificationsDbContext db,
    IAccountDirectory accounts,
    NotificationSender sender,
    TimeProvider clock,
    ILogger<PaymentNotificationHandler> logger)
    : IIntegrationEventHandler<PaymentCompleted>, IIntegrationEventHandler<PaymentFailed>
{
    private static readonly NotificationChannel[] _channels = [NotificationChannel.Sms, NotificationChannel.Push];

    // The .NET 8 [LoggerMessage] generator needs the logger in a field.
    private readonly ILogger<PaymentNotificationHandler> _logger = logger;

    public Task HandleAsync(PaymentCompleted integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return NotifyAsync(integrationEvent, integrationEvent.PaymentId, integrationEvent.CustomerId, NotificationTemplates.For(integrationEvent), cancellationToken);
    }

    public Task HandleAsync(PaymentFailed integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return NotifyAsync(integrationEvent, integrationEvent.PaymentId, integrationEvent.CustomerId, NotificationTemplates.For(integrationEvent), cancellationToken);
    }

    private async Task NotifyAsync(
        IIntegrationEvent integrationEvent, Guid paymentId, Guid customerId, NotificationMessage message, CancellationToken cancellationToken)
    {
        if (await db.Notifications.AnyAsync(n => n.EventId == integrationEvent.EventId, cancellationToken))
        {
            return;
        }

        var customer = await accounts.FindAsync(customerId, cancellationToken);
        if (customer is null)
        {
            LogNoCustomer(paymentId, customerId);
            return;
        }

        var now = clock.GetUtcNow();
        var messages = _channels
            .Select(channel => Notification.Create(
                integrationEvent.EventId, paymentId, customerId, channel, customer.Phone, message.Title, message.Text, now))
            .ToList();

        // The first attempt is made before saving, so the retry worker cannot pick the same message up at the same time.
        foreach (var notification in messages)
        {
            await sender.AttemptAsync(notification, clock.GetUtcNow(), cancellationToken);
        }

        db.Notifications.AddRange(messages);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            // The same event, handled at the same moment by another delivery: that one is kept.
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No account {CustomerId} for payment {PaymentId}: no notification sent.")]
    private partial void LogNoCustomer(Guid paymentId, Guid customerId);
}
