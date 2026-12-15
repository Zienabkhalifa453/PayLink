using System.Collections.Concurrent;

namespace PayLink.MockBillers;

/// <summary>
/// A mock SMS and push provider for the Notifications module (US-8.01, US-8.02). Like the billers, the
/// customer's phone number picks the scenario, so hard case #5 ("SMS provider is down") can be shown on demand.
/// GET /notifications lists what was delivered.
/// </summary>
public static class NotificationProvidersApi
{
    private const int Kept = 200;

    private static readonly ConcurrentQueue<DeliveredMessage> _delivered = new();
    private static readonly ConcurrentDictionary<string, int> _smsAttempts = new();

    public static object Description { get; } = new
    {
        name = "SMS and push provider",
        operations = new[] { "POST sms/v1/messages {to, text}", "POST push/v1/messages {to, title, body}", "GET notifications" },
        scenarios = new Dictionary<string, string>
        {
            ["any other phone"] = "SMS and push delivered",
            ["phone ending 0991"] = "SMS provider down: every SMS gets 503 (hard case #5)",
            ["phone ending 0992"] = "the first SMS to the phone gets 503, later ones are delivered",
            ["phone ending 0993"] = "push provider down: every push gets 503",
        },
    };

    public static IEndpointRouteBuilder MapNotificationProviders(this IEndpointRouteBuilder app)
    {
        app.MapPost("/sms/v1/messages", (SmsRequest request) =>
        {
            if (string.IsNullOrWhiteSpace(request.To) || string.IsNullOrWhiteSpace(request.Text))
            {
                return Results.BadRequest(new { code = "INVALID_REQUEST", message = "to and text are required." });
            }

            var attempt = _smsAttempts.AddOrUpdate(request.To, 1, (_, count) => count + 1);
            if (request.To.EndsWith("0991", StringComparison.Ordinal) || (request.To.EndsWith("0992", StringComparison.Ordinal) && attempt == 1))
            {
                return Results.Problem("SMS gateway unavailable", statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            return Delivered(new DeliveredMessage("sms", request.To, null, request.Text, DateTimeOffset.UtcNow));
        });

        app.MapPost("/push/v1/messages", (PushRequest request) =>
        {
            if (string.IsNullOrWhiteSpace(request.To) || string.IsNullOrWhiteSpace(request.Body))
            {
                return Results.BadRequest(new { code = "INVALID_REQUEST", message = "to and body are required." });
            }

            return request.To.EndsWith("0993", StringComparison.Ordinal)
                ? Results.Problem("Push service unavailable", statusCode: StatusCodes.Status503ServiceUnavailable)
                : Delivered(new DeliveredMessage("push", request.To, request.Title, request.Body, DateTimeOffset.UtcNow));
        });

        app.MapGet("/notifications", () => Results.Ok(_delivered.Reverse()));
        return app;
    }

    private static IResult Delivered(DeliveredMessage message)
    {
        _delivered.Enqueue(message);
        while (_delivered.Count > Kept && _delivered.TryDequeue(out _))
        {
        }

        return Results.Ok(new { id = Guid.NewGuid(), status = "ACCEPTED" });
    }

    public sealed record SmsRequest(string? To, string? Text);

    public sealed record PushRequest(string? To, string? Title, string? Body);

    public sealed record DeliveredMessage(string Channel, string To, string? Title, string Text, DateTimeOffset At);
}
