using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Billers;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.BillerIntegration.Adapters;

/// <summary>
/// AquaCo: SOAP-style XML, slow (§2.4). Every call is an envelope whose Body holds one operation;
/// a refusal is a Fault with AquaCo's own code, translated by the error mapping (hard case #3).
/// </summary>
internal sealed class AquaCoAdapter(
    IHttpClientFactory clients,
    IOptionsMonitor<AquaCoOptions> options,
    ILogger<AquaCoAdapter> logger) : IBillerAdapter
{
    private const string Name = "AquaCo";

    public string BillerCode => "aquaco";

    public Task<Result<SettlementFile>> GetSettlementAsync(DateOnly date, CancellationToken cancellationToken) =>
        throw new NotImplementedException(); // RED STUB

    private AquaCoOptions Options => options.CurrentValue;

    public async Task<Result<decimal>> InquireAsync(string accountNumber, CancellationToken cancellationToken)
    {
        var (body, fault) = await CallAsync(new XElement("GetBill", new XElement("AccountNumber", accountNumber)), cancellationToken);
        return fault switch
        {
            "AQ-404" => BillerErrors.BillNotFound,
            "AQ-400" => BillerErrors.InvalidInput("AquaCo did not accept the account number."),
            null when body?.Name.LocalName == "GetBillResponse" =>
                decimal.Parse((string?)body.Element("AmountDue") ?? string.Empty, NumberStyles.Number, CultureInfo.InvariantCulture),
            _ => throw new HttpRequestException($"{Name} gave no bill (fault {fault ?? "none"})."),
        };
    }

    public async Task<BillerAnswer> PayAsync(BillerPayment payment, CancellationToken cancellationToken)
    {
        var (body, fault) = await CallAsync(
            new XElement(
                "PayBill",
                new XElement("Reference", payment.Reference),
                new XElement("AccountNumber", payment.AccountNumber),
                new XElement("Amount", payment.Amount.ToString("0.00", CultureInfo.InvariantCulture))),
            cancellationToken);

        if (fault is not null)
        {
            return BillerErrors.Refusal(Name, Options, fault, logger);
        }

        return body?.Name.LocalName == "PayBillResponse"
            ? BillerAnswer.Confirmed((string?)body.Element("Receipt"))
            : BillerAnswer.NoAnswer;
    }

    public async Task<BillerAnswer> QueryStatusAsync(string reference, CancellationToken cancellationToken)
    {
        var (body, _) = await CallAsync(new XElement("GetPaymentStatus", new XElement("Reference", reference)), cancellationToken);
        return (string?)body?.Element("Status") switch
        {
            "PAID" => BillerAnswer.Confirmed((string?)body!.Element("Receipt")),
            "REFUSED" => BillerErrors.Refusal(Name, Options, (string?)body!.Element("Code"), logger),
            "NOT_FOUND" => BillerAnswer.NotFound,
            _ => BillerAnswer.NoAnswer,
        };
    }

    /// <summary>Sends one operation; returns the answer element, or the fault code.</summary>
    private async Task<(XElement? Body, string? FaultCode)> CallAsync(XElement operation, CancellationToken cancellationToken)
    {
        var envelope = new XDocument(new XElement("Envelope", new XElement("Body", operation)));
        using var content = new StringContent(envelope.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "text/xml");
        using var response = await clients.CreateClient(BillerHttp.ClientName)
            .PostAsync(BillerHttp.Path(Options, string.Empty), content, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);

        XElement? answer;
        try
        {
            // XDocument.Parse refuses DTDs, so a hostile response cannot pull in external entities.
            answer = XDocument.Parse(text).Root?.Element("Body")?.Elements().FirstOrDefault();
        }
        catch (XmlException)
        {
            return (null, null);
        }

        return answer?.Name.LocalName == "Fault" ? (null, (string?)answer.Element("Code")) : (answer, null);
    }
}
