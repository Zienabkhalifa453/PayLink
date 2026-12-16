using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Notifications.Domain;
using PayLink.Modules.Notifications.Infrastructure;
using PayLink.SharedKernel.Http;
using PayLink.SharedKernel.Results;
using PayLink.SharedKernel.Security;

namespace PayLink.Modules.Notifications.Api;

/// <summary>REST endpoints of the Notifications module, under /api/notifications.</summary>
internal static class NotificationEndpoints
{
    private const int MyListSize = 50;

    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder endpoints, string tag)
    {
        var notifications = endpoints.MapGroup("/api/notifications").WithTags(tag);

        notifications.MapGet("/", async (Guid paymentId, ClaimsPrincipal user, NotificationsDbContext db, CancellationToken ct) =>
                {
                    var messages = await db.Notifications.AsNoTracking()
                        .Where(n => n.PaymentId == paymentId)
                        .OrderBy(n => n.CreatedAt).ThenBy(n => n.Channel)
                        .ToListAsync(ct);

                    return messages.TrueForAll(n => user.CanSee(n.CustomerId))
                        ? Results.Ok(messages.ConvertAll(NotificationView.From))
                        : Error.Forbidden().ToProblem();
                })
            .WithSummary("The SMS and push messages of one payment, with delivery status and attempts (US-8.02 AC3): "
                + "its customer, support or admin only.")
            .RequireAuthorization();

        notifications.MapGet("/me", async (ClaimsPrincipal user, NotificationsDbContext db, CancellationToken ct) =>
                {
                    var me = user.GetUserId();
                    var messages = await db.Notifications.AsNoTracking()
                        .Where(n => n.CustomerId == me)
                        .OrderByDescending(n => n.CreatedAt).ThenBy(n => n.Channel)
                        .Take(MyListSize)
                        .ToListAsync(ct);
                    return Results.Ok(messages.ConvertAll(NotificationView.From));
                })
            .WithSummary($"Your latest {MyListSize} messages, newest first.")
            .RequireAuthorization();

        return endpoints;
    }
}

/// <param name="Attempts">Send attempts so far, the first one included (at most 1 + notifications.retry.max_retries).</param>
/// <param name="NextAttemptAt">When it is tried again; null when Delivered or Undelivered.</param>
public sealed record NotificationView(
    Guid Id,
    Guid PaymentId,
    NotificationChannel Channel,
    string Recipient,
    string Title,
    string Text,
    NotificationStatus Status,
    int Attempts,
    DateTimeOffset? NextAttemptAt,
    string? LastError,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DeliveredAt)
{
    internal static NotificationView From(Notification n) => new(
        n.Id, n.PaymentId, n.Channel, n.Recipient, n.Title, n.Text, n.Status, n.Attempts, n.NextAttemptAt, n.LastError, n.CreatedAt, n.DeliveredAt);
}
