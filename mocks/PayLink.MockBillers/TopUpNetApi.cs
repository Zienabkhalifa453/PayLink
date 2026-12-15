using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace PayLink.MockBillers;

/// <summary>
/// TopUpNet (mobile top-up): REST/JSON, asynchronous (brief §2.4). It accepts a top-up at once and sends
/// the result later to PayLink's callback URL, signed with a shared secret (HMAC-SHA256, D-23).
/// </summary>
public static partial class TopUpNetApi
{
    public const string CallbackClient = "callbacks";

    public const string SignatureHeader = "X-TopUpNet-Signature";

    private const string Biller = "topupnet";

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public static object Description { get; } = new
    {
        code = Biller,
        name = "TopUpNet",
        protocol = "REST/JSON, asynchronous: 202 ACCEPTED, then a signed callback",
        basePath = "/topupnet/v1",
        operations = new[] { "POST topups", "GET topups/{reference}", "GET settlements/{yyyy-MM-dd} (every top-up with SUCCESS or FAILED)" },
        callback = $"POST to the request's callbackUrl, header {SignatureHeader}: sha256=<hex HMAC of the body>",
        scenarios = new Dictionary<string, string>
        {
            ["any other phone"] = "SUCCESS callback",
            ["phone ending 0099"] = "FAILED callback (TN-17, operator rejected the top-up)",
            ["phone ending 0098"] = "SUCCESS callback sent twice (hard case #6)",
            ["phone ending 0097"] = "SUCCESS, then a conflicting FAILED callback",
            ["phone ending 0096"] = "no callback at all",
        },
    };

    public static void MapTopUpNet(this WebApplication app)
    {
        var api = app.MapGroup("/topupnet/v1");

        api.MapPost("/topups", (TopUpRequest request, MockPaymentStore store, IOptions<MockOptions> options,
            IHttpClientFactory clients, ILoggerFactory loggers) =>
        {
            if (string.IsNullOrWhiteSpace(request.Reference) || !PhoneNumber().IsMatch(request.PhoneNumber ?? string.Empty)
                || !Uri.TryCreate(request.CallbackUrl, UriKind.Absolute, out var callbackUrl))
            {
                return Results.BadRequest(new { code = "INVALID_REQUEST", message = "reference, an Egyptian mobile phoneNumber and an absolute callbackUrl are required." });
            }

            var transactionId = $"TN-{RandomNumberGenerator.GetHexString(8)}";
            var recorded = store.Record(Biller, new MockPayment(request.Reference, request.PhoneNumber!, request.Amount, "PENDING", transactionId, null));
            if (recorded.Receipt == transactionId)
            {
                // First time this reference is seen: the result follows later, as a callback.
                var logger = loggers.CreateLogger(typeof(TopUpNetApi));
                _ = Task.Run(() => SendCallbacksAsync(recorded, callbackUrl, store, options.Value, clients.CreateClient(CallbackClient), logger));
            }

            return Results.Accepted(value: new { status = "ACCEPTED", transactionId = recorded.Receipt });
        });

        api.MapGet("/topups/{reference}", (string reference, MockPaymentStore store) =>
            store.Find(Biller, reference) is { } payment
                ? Results.Ok(new { status = payment.Status, transactionId = payment.Receipt, code = payment.Code })
                : Results.NotFound(new { status = "NOT_FOUND" }));

        api.MapGet("/settlements/{day}", (DateOnly day, MockPaymentStore store) =>
            day > DateOnly.FromDateTime(DateTime.UtcNow)
                ? Results.NotFound(new { code = "NO_SETTLEMENT", message = "No settlement file for that day yet." })
                : Results.Ok(new
                {
                    date = day,
                    transactions = store.RecordedOn(Biller, day)
                        .Where(p => p.Status is "SUCCESS" or "FAILED")
                        .Select(p => new { reference = p.Reference, amount = p.Amount, status = p.Status, transactionId = p.Receipt }),
                }));
    }

    /// <summary>"sha256=" + the lower-case hex HMAC-SHA256 of the raw body.</summary>
    public static string Sign(string secret, byte[] body) =>
        "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body)).ToLowerInvariant();

    private static async Task SendCallbacksAsync(
        MockPayment payment, Uri callbackUrl, MockPaymentStore store, MockOptions options, HttpClient client, ILogger logger)
    {
        (string Status, string? Code)[] results = payment.Account[^4..] switch
        {
            "0099" => [("FAILED", "TN-17")],
            "0098" => [("SUCCESS", null), ("SUCCESS", null)],
            "0097" => [("SUCCESS", null), ("FAILED", "TN-17")],
            "0096" => [],
            _ => [("SUCCESS", null)],
        };

        await Task.Delay(options.TopUpNetCallbackDelayMilliseconds);
        if (results.Length > 0)
        {
            // The first final result is TopUpNet's real outcome; anything after it is the faulty extra callback.
            store.Update(Biller, payment with { Status = results[0].Status, Code = results[0].Code });
        }

        foreach (var (status, code) in results)
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(
                new { reference = payment.Reference, transactionId = payment.Receipt, status, code }, _json);
            using var request = new HttpRequestMessage(HttpMethod.Post, callbackUrl) { Content = new ByteArrayContent(body) };
            request.Content.Headers.ContentType = new("application/json");
            request.Headers.Add(SignatureHeader, Sign(options.TopUpNetCallbackSecret, body));
            try
            {
                using var response = await client.SendAsync(request);
                LogCallback(logger, payment.Reference, status, (int)response.StatusCode);
            }
            catch (HttpRequestException ex)
            {
                LogCallbackFailed(logger, ex, payment.Reference, callbackUrl);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "TopUpNet callback for {Reference}: {Status}, PayLink answered {HttpStatus}.")]
    private static partial void LogCallback(ILogger logger, string reference, string status, int httpStatus);

    [LoggerMessage(Level = LogLevel.Warning, Message = "TopUpNet callback for {Reference} could not reach {CallbackUrl}.")]
    private static partial void LogCallbackFailed(ILogger logger, Exception exception, string reference, Uri callbackUrl);

    [GeneratedRegex("^01[0125][0-9]{8}$")]
    private static partial Regex PhoneNumber();
}

public sealed record TopUpRequest(string? Reference, string? PhoneNumber, decimal Amount, string? CallbackUrl);
