using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace PayLink.MockBillers;

/// <summary>
/// ElectroCo API v2 (US-5.05, D-27): the biller changed its API. Every amount is a whole number of piasters
/// (pounds × 100), and every request must be signed with the key ElectroCo gave PayLink. The scenarios are
/// those of v1 (<see cref="ElectroCoApi"/>), and both versions share one payment record per reference.
/// </summary>
public static class ElectroCoV2Api
{
    public const string BasePath = "/electroco/api/v2";

    public const string TimestampHeader = "X-ElectroCo-Timestamp";

    public const string SignatureHeader = "X-ElectroCo-Signature";

    /// <summary>A request signed longer ago than this (or this far ahead) is refused: no replays.</summary>
    public static readonly TimeSpan MaxClockSkew = TimeSpan.FromMinutes(5);

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public static object Description { get; } = new
    {
        code = ElectroCoApi.Biller,
        name = "ElectroCo (API v2)",
        protocol = "REST/JSON, synchronous, signed requests",
        basePath = BasePath,
        operations = new[] { "GET bills/{meterNumber}", "POST payments", "GET payments/{reference}", "GET settlements/{yyyy-MM-dd}" },
        amounts = "whole piasters: amountDuePiasters, amountPiasters (350.00 EGP = 35000)",
        signing = $"{TimestampHeader}: unix seconds; {SignatureHeader}: sha256=<hex HMAC-SHA256 with Mock:ElectroCoSigningKey of \"{{timestamp}}.{{METHOD}}.{{path and query}}.{{body}}\">",
        unsigned = "a missing, wrong or stale signature gets 401 INVALID_SIGNATURE, and nothing is recorded",
        scenarios = "the same as v1",
    };

    public static void MapElectroCoV2(this WebApplication app)
    {
        var api = app.MapGroup(BasePath);

        api.MapGet("/bills/{meterNumber}", (string meterNumber, HttpContext http, IOptions<MockOptions> options) =>
            Unsigned(http, string.Empty, options.Value)
            ?? ElectroCoApi.BillProblem(meterNumber)
            ?? Results.Ok(new { meterNumber, amountDuePiasters = ToPiasters(ElectroCoApi.AmountDue), currency = "EGP" }));

        api.MapPost("/payments", async (HttpContext http, MockPaymentStore store, IOptions<MockOptions> options) =>
        {
            using var reader = new StreamReader(http.Request.Body, Encoding.UTF8);
            var body = await reader.ReadToEndAsync(http.RequestAborted);
            if (Unsigned(http, body, options.Value) is { } unsigned)
            {
                return unsigned;
            }

            var request = Parse(body);
            if (request is null || !ElectroCoApi.IsMeter(request.MeterNumber) || string.IsNullOrWhiteSpace(request.Reference) || request.AmountPiasters <= 0)
            {
                return Results.BadRequest(new { code = "INVALID_REQUEST", message = "reference, an 11-digit meterNumber and a whole positive amountPiasters are required." });
            }

            var payment = ElectroCoApi.Take(
                store, request.Reference!, request.MeterNumber!, request.AmountPiasters / 100m, "v2", request.AmountPiasters);
            if (!await ElectroCoApi.AnswerAfterDelayAsync(payment, options.Value, http.RequestAborted))
            {
                return Results.Empty;
            }

            return ElectroCoApi.RepliesPaid(payment)
                ? Results.Ok(new { status = "PAID", receiptNumber = payment.Receipt, amountPiasters = ToPiasters(payment.Amount) })
                : ElectroCoApi.Refused(payment);
        });

        api.MapGet("/payments/{reference}", async (string reference, MockPaymentStore store, HttpContext http, IOptions<MockOptions> options) =>
        {
            if (Unsigned(http, string.Empty, options.Value) is { } unsigned)
            {
                return unsigned;
            }

            var payment = store.Find(ElectroCoApi.Biller, reference);
            if (payment is null)
            {
                return Results.NotFound(new { status = "NOT_FOUND" });
            }

            if (ElectroCoApi.NeverAnswersStatus(payment) && !await Waiting.DelayAsync(ElectroCoApi.Forever, http.RequestAborted))
            {
                return Results.Empty;
            }

            return Results.Ok(new { status = payment.Status, receiptNumber = payment.Receipt, code = payment.Code, amountPiasters = ToPiasters(payment.Amount) });
        });

        api.MapGet("/settlements/{day}", (DateOnly day, MockPaymentStore store, HttpContext http, IOptions<MockOptions> options) =>
            Unsigned(http, string.Empty, options.Value)
            ?? (ElectroCoApi.IsFuture(day)
                ? ElectroCoApi.NoSettlement()
                : Results.Ok(new
                {
                    date = day,
                    payments = ElectroCoApi.Settled(store, day)
                        .Select(s => new { reference = s.Payment.Reference, amountPiasters = ToPiasters(s.Amount), receiptNumber = s.Payment.Receipt }),
                })));
    }

    /// <summary>"sha256=" + the lower-case hex HMAC-SHA256 of "{timestamp}.{METHOD}.{path and query}.{body}".</summary>
    public static string Sign(string key, string timestamp, string method, string pathAndQuery, string body)
    {
        ArgumentNullException.ThrowIfNull(key);
        var data = Encoding.UTF8.GetBytes($"{timestamp}.{method.ToUpperInvariant()}.{pathAndQuery}.{body}");
        return "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), data)).ToLowerInvariant();
    }

    private static long ToPiasters(decimal pounds) => decimal.ToInt64(decimal.Round(pounds * 100m, 0, MidpointRounding.AwayFromZero));

    /// <summary>401 INVALID_SIGNATURE when the request is not signed with the agreed key; null when it is.</summary>
    private static IResult? Unsigned(HttpContext http, string body, MockOptions options)
    {
        var timestamp = http.Request.Headers[TimestampHeader].ToString();
        var given = http.Request.Headers[SignatureHeader].ToString();
        var fresh = long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            && (DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(seconds)).Duration() <= MaxClockSkew;
        var pathAndQuery = http.Request.Path.ToUriComponent() + http.Request.QueryString.ToUriComponent();
        var expected = Sign(options.ElectroCoSigningKey, timestamp, http.Request.Method, pathAndQuery, body);

        return fresh && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(given))
            ? null
            : Results.Json(new { code = "INVALID_SIGNATURE", message = "The request signature could not be verified." }, statusCode: StatusCodes.Status401Unauthorized);
    }

    private static ElectroCoV2PaymentRequest? Parse(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<ElectroCoV2PaymentRequest>(body, _json);
        }
        catch (JsonException)
        {
            return null; // e.g. an amount in pounds (350.00) where v2 wants whole piasters.
        }
    }
}

public sealed record ElectroCoV2PaymentRequest(string? Reference, string? MeterNumber, long AmountPiasters);
