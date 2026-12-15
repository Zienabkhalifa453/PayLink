using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Options;

namespace PayLink.MockBillers;

/// <summary>
/// AquaCo (water): SOAP-style XML, slow (brief §2.4). One endpoint; the element inside Body names the
/// operation. Errors are SOAP faults (HTTP 500) with AquaCo's own codes.
/// </summary>
public static partial class AquaCoApi
{
    public const decimal AmountDue = 200.00m;

    private const string Biller = "aquaco";

    public static object Description { get; } = new
    {
        code = Biller,
        name = "AquaCo",
        protocol = "SOAP-style XML, slow (Mock:AquaCoDelayMilliseconds, 3.9 s)",
        endpoint = "POST /aquaco/soap",
        operations = new[] { "GetBill", "PayBill", "GetPaymentStatus", "GetSettlementFile (CSV inside the answer; AQ-404 for a day still to come)" },
        scenarios = new Dictionary<string, string>
        {
            ["any other 10-digit account"] = "owes 200.00; payment confirmed",
            ["0000000000"] = "unknown account: fault AQ-404",
            ["account ending 201"] = "payment refused: fault AQ-201 (account closed)",
            ["account ending 299"] = "payment refused: fault AQ-299 (a code PayLink does not know)",
            ["amount above 200.00"] = "payment refused: fault AQ-310",
        },
    };

    public static void MapAquaCo(this WebApplication app)
    {
        app.MapPost("/aquaco/soap", async (HttpContext http, MockPaymentStore store, IOptions<MockOptions> options) =>
        {
            XElement? operation;
            try
            {
                var envelope = await XDocument.LoadAsync(http.Request.Body, LoadOptions.None, http.RequestAborted);
                operation = envelope.Root?.Element("Body")?.Elements().FirstOrDefault();
            }
            catch (XmlException)
            {
                return Fault("AQ-400", "The request is not valid XML.");
            }

            if (!await Waiting.DelayAsync(TimeSpan.FromMilliseconds(options.Value.AquaCoDelayMilliseconds), http.RequestAborted))
            {
                return Results.Empty;
            }

            return operation?.Name.LocalName switch
            {
                "GetBill" => GetBill(operation),
                "PayBill" => PayBill(operation, store),
                "GetPaymentStatus" => GetPaymentStatus(operation, store),
                "GetSettlementFile" => GetSettlementFile(operation, store),
                _ => Fault("AQ-400", "Unknown operation."),
            };
        });
    }

    private static IResult GetBill(XElement operation)
    {
        var account = (string?)operation.Element("AccountNumber") ?? string.Empty;
        if (!AccountNumber().IsMatch(account))
        {
            return Fault("AQ-400", "An account number has 10 digits.");
        }

        return account == "0000000000"
            ? Fault("AQ-404", "Account not found.")
            : Respond(new XElement(
                "GetBillResponse",
                new XElement("AccountNumber", account),
                new XElement("AmountDue", Amount(AmountDue))));
    }

    private static IResult PayBill(XElement operation, MockPaymentStore store)
    {
        var reference = (string?)operation.Element("Reference") ?? string.Empty;
        var account = (string?)operation.Element("AccountNumber") ?? string.Empty;
        if (reference.Length == 0 || !AccountNumber().IsMatch(account)
            || !decimal.TryParse((string?)operation.Element("Amount"), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
        {
            return Fault("AQ-400", "Reference, a 10-digit AccountNumber and Amount are required.");
        }

        var refusal = account[^3..] switch
        {
            "201" => ("AQ-201", "Account closed."),
            "299" => ("AQ-299", "Unspecified error."),
            _ when amount > AmountDue => ("AQ-310", "Amount is more than the bill."),
            _ => default((string Code, string Message)?),
        };

        var payment = store.Record(Biller, refusal is { } refused
            ? new MockPayment(reference, account, amount, "REFUSED", null, refused.Code)
            : new MockPayment(reference, account, amount, "PAID", $"AQ-{RandomNumberGenerator.GetHexString(8)}", null));

        return payment.Status == "PAID"
            ? Respond(new XElement("PayBillResponse", new XElement("Receipt", payment.Receipt)))
            : Fault(payment.Code!, refusal?.Message ?? "Refused.");
    }

    private static IResult GetPaymentStatus(XElement operation, MockPaymentStore store)
    {
        var payment = store.Find(Biller, (string?)operation.Element("Reference") ?? string.Empty);
        return Respond(new XElement(
            "GetPaymentStatusResponse",
            new XElement("Status", payment?.Status ?? "NOT_FOUND"),
            new XElement("Receipt", payment?.Receipt ?? string.Empty),
            new XElement("Code", payment?.Code ?? string.Empty)));
    }

    private static IResult GetSettlementFile(XElement operation, MockPaymentStore store)
    {
        if (!DateOnly.TryParseExact((string?)operation.Element("Date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            return Fault("AQ-400", "Date must be yyyy-MM-dd.");
        }

        if (day > DateOnly.FromDateTime(DateTime.UtcNow))
        {
            return Fault("AQ-404", "No settlement file for that day yet.");
        }

        var csv = new StringBuilder("reference,amount,receipt\n");
        foreach (var payment in store.RecordedOn(Biller, day).Where(p => p.Status == "PAID"))
        {
            csv.Append(CultureInfo.InvariantCulture, $"{payment.Reference},{Amount(payment.Amount)},{payment.Receipt}\n");
        }

        return Respond(new XElement(
            "GetSettlementFileResponse",
            new XElement("Date", day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            new XElement("File", new XCData(csv.ToString()))));
    }

    private static IResult Respond(XElement body, int status = StatusCodes.Status200OK) =>
        Results.Content(
            new XDocument(new XElement("Envelope", new XElement("Body", body))).ToString(SaveOptions.DisableFormatting),
            "text/xml",
            Encoding.UTF8,
            status);

    private static IResult Fault(string code, string message) =>
        Respond(
            new XElement("Fault", new XElement("Code", code), new XElement("Message", message)),
            StatusCodes.Status500InternalServerError);

    private static string Amount(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    [GeneratedRegex("^[0-9]{10}$")]
    private static partial Regex AccountNumber();
}
