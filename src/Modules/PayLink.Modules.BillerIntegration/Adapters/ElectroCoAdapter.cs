using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Billers;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.BillerIntegration.Adapters;

/// <summary>
/// ElectroCo: REST/JSON, synchronous. The answer to a payment is the result (§2.4).
/// Billers:ElectroCo:ApiVersion (billers.electroco.api_version) picks its API, read on every call:
/// v1 sends amounts in pounds; v2 (US-5.05, D-27) sends whole piasters and signs every request with
/// HMAC-SHA256 under the key ElectroCo issued. Everything else in PayLink works in pounds, whichever version.
/// </summary>
internal sealed partial class ElectroCoAdapter(
    IHttpClientFactory clients,
    IOptionsMonitor<ElectroCoOptions> options,
    TimeProvider clock,
    ILogger<ElectroCoAdapter> logger) : IBillerAdapter
{
    public const string TimestampHeader = "X-ElectroCo-Timestamp";

    public const string SignatureHeader = "X-ElectroCo-Signature";

    /// <summary>ElectroCo v2's error code for a request it could not verify; mapped in Billers:ElectroCo:Errors.</summary>
    public const string InvalidSignature = "INVALID_SIGNATURE";

    private const string Name = "ElectroCo";

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public string BillerCode => "electroco";

    private HttpClient Client => clients.CreateClient(BillerHttp.ClientName);

    public async Task<Result<decimal>> InquireAsync(string accountNumber, CancellationToken cancellationToken)
    {
        var api = options.CurrentValue;
        using var response = await SendAsync(api, HttpMethod.Get, $"bills/{Uri.EscapeDataString(accountNumber)}", null, cancellationToken);
        switch (response.StatusCode)
        {
            case HttpStatusCode.OK when api.UsesV2:
                return FromPiasters((await response.Content.ReadFromJsonAsync<BillV2>(cancellationToken))!.AmountDuePiasters);
            case HttpStatusCode.OK:
                return (await response.Content.ReadFromJsonAsync<Bill>(cancellationToken))!.AmountDue;
            case HttpStatusCode.NotFound:
                return BillerErrors.BillNotFound;
            case HttpStatusCode.BadRequest:
                return BillerErrors.InvalidInput("ElectroCo did not accept the meter number.");
            case HttpStatusCode.Unauthorized:
                LogSignatureRejected(logger, "bill inquiry for meter", accountNumber);
                throw new HttpRequestException($"{Name} rejected the signature of a bill inquiry.");
            default:
                throw new HttpRequestException($"{Name} answered {(int)response.StatusCode} to a bill inquiry.");
        }
    }

    public async Task<BillerAnswer> PayAsync(BillerPayment payment, CancellationToken cancellationToken)
    {
        var api = options.CurrentValue;
        object body = api.UsesV2
            ? new { reference = payment.Reference, meterNumber = payment.AccountNumber, amountPiasters = ToPiasters(payment.Amount) }
            : new { reference = payment.Reference, meterNumber = payment.AccountNumber, amount = payment.Amount };
        using var response = await SendAsync(api, HttpMethod.Post, "payments", body, cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.OK:
                var paid = await response.Content.ReadFromJsonAsync<PaymentStatus>(cancellationToken);
                return paid?.Status == "PAID" ? BillerAnswer.Confirmed(paid.ReceiptNumber) : BillerAnswer.NoAnswer;
            case HttpStatusCode.UnprocessableEntity or HttpStatusCode.BadRequest:
                var refusal = await response.Content.ReadFromJsonAsync<PaymentStatus>(cancellationToken);
                return BillerErrors.Refusal(Name, api, refusal?.Code, logger);
            case HttpStatusCode.Unauthorized:
                // ElectroCo checks the signature before it looks at the payment, so it took nothing: a refusal.
                LogSignatureRejected(logger, "payment", payment.Reference);
                return BillerErrors.Refusal(Name, api, InvalidSignature, logger);
            default:
                // A server error does not say whether ElectroCo took the payment.
                return BillerAnswer.NoAnswer;
        }
    }

    public async Task<BillerAnswer> QueryStatusAsync(string reference, CancellationToken cancellationToken)
    {
        var api = options.CurrentValue;
        using var response = await SendAsync(api, HttpMethod.Get, $"payments/{Uri.EscapeDataString(reference)}", null, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return BillerAnswer.NotFound;
        }

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            LogSignatureRejected(logger, "status inquiry for payment", reference);
            return BillerAnswer.NoAnswer; // The question was not answered; ask again later.
        }

        if (response.StatusCode != HttpStatusCode.OK)
        {
            return BillerAnswer.NoAnswer;
        }

        var status = await response.Content.ReadFromJsonAsync<PaymentStatus>(cancellationToken);
        return status?.Status switch
        {
            "PAID" => BillerAnswer.Confirmed(status.ReceiptNumber),
            "REFUSED" => BillerErrors.Refusal(Name, api, status.Code, logger),
            _ => BillerAnswer.NoAnswer,
        };
    }

    /// <summary>GET settlements/{yyyy-MM-dd}: JSON, one entry per payment ElectroCo recorded as PAID that day; 404 when there is no file.</summary>
    public async Task<Result<SettlementFile>> GetSettlementAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var api = options.CurrentValue;
        using var response = await SendAsync(api, HttpMethod.Get, $"settlements/{BillerErrors.Day(date)}", null, cancellationToken);
        switch (response.StatusCode)
        {
            case HttpStatusCode.NotFound:
                return BillerErrors.SettlementMissing(Name, date);
            case HttpStatusCode.Unauthorized:
                LogSignatureRejected(logger, "settlement file for", BillerErrors.Day(date));
                throw new HttpRequestException($"{Name} rejected the signature of a settlement request.");
            case not HttpStatusCode.OK:
                throw new HttpRequestException($"{Name} answered {(int)response.StatusCode} to a settlement request.");
        }

        var lines = api.UsesV2
            ? ((await response.Content.ReadFromJsonAsync<SettlementV2>(cancellationToken))?.Payments ?? [])
                .ConvertAll(p => new SettlementLine(p.Reference, FromPiasters(p.AmountPiasters), p.ReceiptNumber))
            : ((await response.Content.ReadFromJsonAsync<Settlement>(cancellationToken))?.Payments ?? [])
                .ConvertAll(p => new SettlementLine(p.Reference, p.Amount, p.ReceiptNumber));
        return new SettlementFile(BillerCode, date, lines);
    }

    /// <summary>"sha256=" + the lower-case hex HMAC-SHA256 of "{timestamp}.{METHOD}.{path and query}.{body}", as ElectroCo v2 checks it.</summary>
    internal static string Sign(string key, string timestamp, string method, string pathAndQuery, string body)
    {
        var data = Encoding.UTF8.GetBytes($"{timestamp}.{method.ToUpperInvariant()}.{pathAndQuery}.{body}");
        return "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), data)).ToLowerInvariant();
    }

    /// <summary>Pounds to whole piasters. A fraction of a piaster is refused, never rounded away.</summary>
    internal static long ToPiasters(decimal pounds)
    {
        var piasters = pounds * 100m;
        return piasters == decimal.Truncate(piasters)
            ? decimal.ToInt64(piasters)
            : throw new ArgumentOutOfRangeException(nameof(pounds), pounds, "ElectroCo v2 takes whole piasters only.");
    }

    internal static decimal FromPiasters(long piasters) => piasters * 0.01m;

    private async Task<HttpResponseMessage> SendAsync(
        ElectroCoOptions api, HttpMethod method, string relative, object? body, CancellationToken cancellationToken)
    {
        var client = Client;
        var basePath = api.UsesV2 ? api.V2BasePath : api.BasePath;
        using var request = new HttpRequestMessage(method, new Uri($"{basePath.Trim('/')}/{relative}", UriKind.Relative));
        var json = body is null ? string.Empty : JsonSerializer.Serialize(body, _json);
        if (body is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        if (api.UsesV2)
        {
            var timestamp = clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
            var pathAndQuery = new Uri(client.BaseAddress!, request.RequestUri!).PathAndQuery;
            request.Headers.Add(TimestampHeader, timestamp);
            request.Headers.Add(SignatureHeader, Sign(api.SigningKey, timestamp, method.Method, pathAndQuery, json));
        }

        return await client.SendAsync(request, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "ElectroCo rejected the signature of the {Operation} {Subject} (API v2): check Billers:ElectroCo:SigningKey.")]
    private static partial void LogSignatureRejected(ILogger logger, string operation, string subject);

    private sealed record Bill(decimal AmountDue);

    private sealed record BillV2(long AmountDuePiasters);

    private sealed record PaymentStatus(string? Status, string? ReceiptNumber, string? Code);

    private sealed record Settlement(List<SettlementPayment>? Payments);

    private sealed record SettlementPayment(string Reference, decimal Amount, string? ReceiptNumber);

    private sealed record SettlementV2(List<SettlementPaymentV2>? Payments);

    private sealed record SettlementPaymentV2(string Reference, long AmountPiasters, string? ReceiptNumber);
}
