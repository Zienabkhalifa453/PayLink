using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Billers;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.BillerIntegration.Adapters;

/// <summary>ElectroCo: REST/JSON, synchronous. The answer to a payment is the result (§2.4).</summary>
internal sealed class ElectroCoAdapter(
    IHttpClientFactory clients,
    IOptionsMonitor<ElectroCoOptions> options,
    ILogger<ElectroCoAdapter> logger) : IBillerAdapter
{
    private const string Name = "ElectroCo";

    public string BillerCode => "electroco";

    private HttpClient Client => clients.CreateClient(BillerHttp.ClientName);

    private ElectroCoOptions Options => options.CurrentValue;

    public async Task<Result<decimal>> InquireAsync(string accountNumber, CancellationToken cancellationToken)
    {
        using var response = await Client.GetAsync(
            BillerHttp.Path(Options, $"bills/{Uri.EscapeDataString(accountNumber)}"), cancellationToken);
        return response.StatusCode switch
        {
            HttpStatusCode.OK => (await response.Content.ReadFromJsonAsync<Bill>(cancellationToken))!.AmountDue,
            HttpStatusCode.NotFound => BillerErrors.BillNotFound,
            HttpStatusCode.BadRequest => BillerErrors.InvalidInput("ElectroCo did not accept the meter number."),
            _ => throw new HttpRequestException($"{Name} answered {(int)response.StatusCode} to a bill inquiry."),
        };
    }

    public async Task<BillerAnswer> PayAsync(BillerPayment payment, CancellationToken cancellationToken)
    {
        using var response = await Client.PostAsJsonAsync(
            BillerHttp.Path(Options, "payments"),
            new { reference = payment.Reference, meterNumber = payment.AccountNumber, amount = payment.Amount },
            cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.OK:
                var paid = await response.Content.ReadFromJsonAsync<PaymentStatus>(cancellationToken);
                return paid?.Status == "PAID" ? BillerAnswer.Confirmed(paid.ReceiptNumber) : BillerAnswer.NoAnswer;
            case HttpStatusCode.UnprocessableEntity or HttpStatusCode.BadRequest:
                var refusal = await response.Content.ReadFromJsonAsync<PaymentStatus>(cancellationToken);
                return BillerErrors.Refusal(Name, Options, refusal?.Code, logger);
            default:
                // A server error does not say whether ElectroCo took the payment.
                return BillerAnswer.NoAnswer;
        }
    }

    public async Task<BillerAnswer> QueryStatusAsync(string reference, CancellationToken cancellationToken)
    {
        using var response = await Client.GetAsync(
            BillerHttp.Path(Options, $"payments/{Uri.EscapeDataString(reference)}"), cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return BillerAnswer.NotFound;
        }

        if (response.StatusCode != HttpStatusCode.OK)
        {
            return BillerAnswer.NoAnswer;
        }

        var status = await response.Content.ReadFromJsonAsync<PaymentStatus>(cancellationToken);
        return status?.Status switch
        {
            "PAID" => BillerAnswer.Confirmed(status.ReceiptNumber),
            "REFUSED" => BillerErrors.Refusal(Name, Options, status.Code, logger),
            _ => BillerAnswer.NoAnswer,
        };
    }

    /// <summary>GET settlements/{yyyy-MM-dd}: JSON, one entry per payment ElectroCo recorded as PAID that day; 404 when there is no file.</summary>
    public async Task<Result<SettlementFile>> GetSettlementAsync(DateOnly date, CancellationToken cancellationToken)
    {
        using var response = await Client.GetAsync(BillerHttp.Path(Options, $"settlements/{BillerErrors.Day(date)}"), cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return BillerErrors.SettlementMissing(Name, date);
        }

        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new HttpRequestException($"{Name} answered {(int)response.StatusCode} to a settlement request.");
        }

        var file = await response.Content.ReadFromJsonAsync<Settlement>(cancellationToken);
        return new SettlementFile(
            BillerCode, date, (file?.Payments ?? []).ConvertAll(p => new SettlementLine(p.Reference, p.Amount, p.ReceiptNumber)));
    }

    private sealed record Bill(decimal AmountDue);

    private sealed record PaymentStatus(string? Status, string? ReceiptNumber, string? Code);

    private sealed record Settlement(List<SettlementPayment>? Payments);

    private sealed record SettlementPayment(string Reference, decimal Amount, string? ReceiptNumber);
}
