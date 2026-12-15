using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace PayLink.MockBillers;

/// <summary>
/// ElectroCo (electricity): REST/JSON, answers at once (brief §2.4). API v1 sends amounts in pounds and is not
/// signed; v2 (<see cref="ElectroCoV2Api"/>, US-5.05) changes the wire format but keeps the same scenarios,
/// so both versions share the scenario code below.
/// </summary>
public static partial class ElectroCoApi
{
    public const decimal AmountDue = 350.00m;

    internal const string Biller = "electroco";

    /// <summary>Longer than any caller waits: "never answers".</summary>
    internal static readonly TimeSpan Forever = TimeSpan.FromMinutes(10);

    public static object Description { get; } = new
    {
        code = Biller,
        name = "ElectroCo",
        protocol = "REST/JSON, synchronous",
        basePath = "/electroco/api/v1",
        operations = new[] { "GET bills/{meterNumber}", "POST payments", "GET payments/{reference}", "GET settlements/{yyyy-MM-dd}" },
        scenarios = new Dictionary<string, string>
        {
            ["any other 11-digit meter"] = "owes 350.00; payment confirmed at once",
            ["00000000000"] = "unknown meter: METER_NOT_FOUND",
            ["meter ending 912"] = "payment confirmed after Mock:ElectroCoSlowSeconds (12 s, hard case #2)",
            ["meter ending 913"] = "payment taken but never answered; a status inquiry says PAID",
            ["meter ending 914"] = "payment refused but never answered; a status inquiry says REFUSED",
            ["meter ending 915"] = "no answer to the payment or to status inquiries",
            ["meter ending 916"] = "the reply refuses with E-41, but ElectroCo recorded it as PAID: it is in the settlement file (hard case #7)",
            ["meter ending 917"] = "payment confirmed; the settlement file shows 1.00 more",
            ["meter ending 918"] = "payment confirmed, but left out of the settlement file",
            ["meter ending 999"] = "payment refused with E-41 (meter disconnected)",
        },
        settlement = "GET settlements/{day}: the PAID payments recorded that UTC day; 404 for a day still to come",
        versions = "v1 here; v2 at /electroco/api/v2 has the same scenarios with amounts in piasters and signed requests",
    };

    public static void MapElectroCo(this WebApplication app)
    {
        var api = app.MapGroup("/electroco/api/v1");

        api.MapGet("/bills/{meterNumber}", (string meterNumber) =>
            BillProblem(meterNumber) ?? Results.Ok(new { meterNumber, amountDue = AmountDue, currency = "EGP" }));

        api.MapPost("/payments", async (ElectroCoPaymentRequest request, MockPaymentStore store, IOptions<MockOptions> options, HttpContext http) =>
        {
            if (!IsMeter(request.MeterNumber) || string.IsNullOrWhiteSpace(request.Reference))
            {
                return Results.BadRequest(new { code = "INVALID_REQUEST", message = "reference and an 11-digit meterNumber are required." });
            }

            var payment = Take(store, request.Reference, request.MeterNumber!, request.Amount, "v1", request.Amount);
            if (!await AnswerAfterDelayAsync(payment, options.Value, http.RequestAborted))
            {
                return Results.Empty; // PayLink hung up; the payment stays recorded.
            }

            return RepliesPaid(payment)
                ? Results.Ok(new { status = "PAID", receiptNumber = payment.Receipt })
                : Refused(payment);
        });

        api.MapGet("/payments/{reference}", async (string reference, MockPaymentStore store, HttpContext http) =>
        {
            var payment = store.Find(Biller, reference);
            if (payment is null)
            {
                return Results.NotFound(new { status = "NOT_FOUND" });
            }

            if (NeverAnswersStatus(payment) && !await Waiting.DelayAsync(Forever, http.RequestAborted))
            {
                return Results.Empty;
            }

            return Results.Ok(new { status = payment.Status, receiptNumber = payment.Receipt, code = payment.Code });
        });

        api.MapGet("/settlements/{day}", (DateOnly day, MockPaymentStore store) =>
            IsFuture(day)
                ? NoSettlement()
                : Results.Ok(new
                {
                    date = day,
                    payments = Settled(store, day).Select(s => new { reference = s.Payment.Reference, amount = s.Amount, receiptNumber = s.Payment.Receipt }),
                }));
    }

    internal static bool IsMeter(string? meter) => MeterNumber().IsMatch(meter ?? string.Empty);

    /// <summary>The answer to a bill inquiry when there is no bill; null when the meter owes <see cref="AmountDue"/>.</summary>
    internal static IResult? BillProblem(string meterNumber)
    {
        if (!IsMeter(meterNumber))
        {
            return Results.BadRequest(new { code = "INVALID_METER", message = "A meter number has 11 digits." });
        }

        return meterNumber == "00000000000"
            ? Results.NotFound(new { code = "METER_NOT_FOUND", message = "No such meter." })
            : null;
    }

    /// <summary>Records the payment before answering, like a real biller; the meter picks the scenario.</summary>
    internal static MockPayment Take(
        MockPaymentStore store, string reference, string meter, decimal amount, string apiVersion, decimal receivedAmount)
    {
        var refuses = meter.EndsWith("999", StringComparison.Ordinal) || meter.EndsWith("914", StringComparison.Ordinal);
        return store.Record(Biller, new MockPayment(
            reference, meter, amount,
            refuses ? "REFUSED" : "PAID",
            refuses ? null : $"EC-{RandomNumberGenerator.GetHexString(8)}",
            refuses ? "E-41" : null)
        {
            ApiVersion = apiVersion,
            ReceivedAmount = receivedAmount,
        });
    }

    /// <summary>Waits as the scenario says before answering; false when PayLink hung up first.</summary>
    internal static async Task<bool> AnswerAfterDelayAsync(MockPayment payment, MockOptions options, CancellationToken aborted)
    {
        var wait = payment.Account[^3..] switch
        {
            "912" => TimeSpan.FromSeconds(options.ElectroCoSlowSeconds),
            "913" or "914" or "915" => Forever,
            _ => TimeSpan.Zero,
        };
        return wait <= TimeSpan.Zero || await Waiting.DelayAsync(wait, aborted);
    }

    /// <summary>916: ElectroCo's own records say PAID, but its reply says refused (hard case #7).</summary>
    internal static bool RepliesPaid(MockPayment payment) =>
        payment.Status == "PAID" && !payment.Account.EndsWith("916", StringComparison.Ordinal);

    internal static IResult Refused(MockPayment payment) =>
        Results.UnprocessableEntity(new { code = payment.Code ?? "E-41", message = "Meter is disconnected." });

    internal static bool NeverAnswersStatus(MockPayment payment) => payment.Account.EndsWith("915", StringComparison.Ordinal);

    internal static bool IsFuture(DateOnly day) => day > DateOnly.FromDateTime(DateTime.UtcNow);

    internal static IResult NoSettlement() =>
        Results.NotFound(new { code = "NO_SETTLEMENT", message = "No settlement file for that day yet." });

    /// <summary>The settlement file's lines for a day, in pounds: 917 shows 1.00 more, 918 is left out.</summary>
    internal static IEnumerable<(MockPayment Payment, decimal Amount)> Settled(MockPaymentStore store, DateOnly day) =>
        store.RecordedOn(Biller, day)
            .Where(p => p.Status == "PAID" && !p.Account.EndsWith("918", StringComparison.Ordinal))
            .Select(p => (p, p.Account.EndsWith("917", StringComparison.Ordinal) ? p.Amount + 1.00m : p.Amount));

    [GeneratedRegex("^[0-9]{11}$")]
    private static partial Regex MeterNumber();
}

public sealed record ElectroCoPaymentRequest(string? Reference, string? MeterNumber, decimal Amount);
