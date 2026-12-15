using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace PayLink.MockBillers;

/// <summary>ElectroCo (electricity): REST/JSON, answers at once (brief §2.4).</summary>
public static partial class ElectroCoApi
{
    public const decimal AmountDue = 350.00m;

    private const string Biller = "electroco";

    /// <summary>Longer than any caller waits: "never answers".</summary>
    private static readonly TimeSpan _forever = TimeSpan.FromMinutes(10);

    public static object Description { get; } = new
    {
        code = Biller,
        name = "ElectroCo",
        protocol = "REST/JSON, synchronous",
        basePath = "/electroco/api/v1",
        operations = new[] { "GET bills/{meterNumber}", "POST payments", "GET payments/{reference}" },
        scenarios = new Dictionary<string, string>
        {
            ["any other 11-digit meter"] = "owes 350.00; payment confirmed at once",
            ["00000000000"] = "unknown meter: METER_NOT_FOUND",
            ["meter ending 912"] = "payment confirmed after Mock:ElectroCoSlowSeconds (12 s, hard case #2)",
            ["meter ending 913"] = "payment taken but never answered; a status inquiry says PAID",
            ["meter ending 914"] = "payment refused but never answered; a status inquiry says REFUSED",
            ["meter ending 915"] = "no answer to the payment or to status inquiries",
            ["meter ending 999"] = "payment refused with E-41 (meter disconnected)",
        },
    };

    public static void MapElectroCo(this WebApplication app)
    {
        var api = app.MapGroup("/electroco/api/v1");

        api.MapGet("/bills/{meterNumber}", (string meterNumber) =>
        {
            if (!MeterNumber().IsMatch(meterNumber))
            {
                return Results.BadRequest(new { code = "INVALID_METER", message = "A meter number has 11 digits." });
            }

            return meterNumber == "00000000000"
                ? Results.NotFound(new { code = "METER_NOT_FOUND", message = "No such meter." })
                : Results.Ok(new { meterNumber, amountDue = AmountDue, currency = "EGP" });
        });

        api.MapPost("/payments", async (ElectroCoPaymentRequest request, MockPaymentStore store, IOptions<MockOptions> options, HttpContext http) =>
        {
            if (!MeterNumber().IsMatch(request.MeterNumber ?? string.Empty) || string.IsNullOrWhiteSpace(request.Reference))
            {
                return Results.BadRequest(new { code = "INVALID_REQUEST", message = "reference and an 11-digit meterNumber are required." });
            }

            var meter = request.MeterNumber!;
            var refuses = meter.EndsWith("999", StringComparison.Ordinal) || meter.EndsWith("914", StringComparison.Ordinal);
            var payment = store.Record(Biller, new MockPayment(
                request.Reference, meter, request.Amount,
                refuses ? "REFUSED" : "PAID",
                refuses ? null : $"EC-{RandomNumberGenerator.GetHexString(8)}",
                refuses ? "E-41" : null));

            var wait = meter[^3..] switch
            {
                "912" => TimeSpan.FromSeconds(options.Value.ElectroCoSlowSeconds),
                "913" or "914" or "915" => _forever,
                _ => TimeSpan.Zero,
            };
            if (wait > TimeSpan.Zero && !await Waiting.DelayAsync(wait, http.RequestAborted))
            {
                return Results.Empty; // PayLink hung up; the payment stays recorded.
            }

            return payment.Status == "PAID"
                ? Results.Ok(new { status = "PAID", receiptNumber = payment.Receipt })
                : Results.UnprocessableEntity(new { code = payment.Code, message = "Meter is disconnected." });
        });

        api.MapGet("/payments/{reference}", async (string reference, MockPaymentStore store, HttpContext http) =>
        {
            var payment = store.Find(Biller, reference);
            if (payment is null)
            {
                return Results.NotFound(new { status = "NOT_FOUND" });
            }

            if (payment.Account.EndsWith("915", StringComparison.Ordinal) && !await Waiting.DelayAsync(_forever, http.RequestAborted))
            {
                return Results.Empty;
            }

            return Results.Ok(new { status = payment.Status, receiptNumber = payment.Receipt, code = payment.Code });
        });
    }

    [GeneratedRegex("^[0-9]{11}$")]
    private static partial Regex MeterNumber();
}

public sealed record ElectroCoPaymentRequest(string? Reference, string? MeterNumber, decimal Amount);
