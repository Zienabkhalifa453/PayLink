using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Billers;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.BillerIntegration.Adapters;

/// <summary>
/// TopUpNet: REST/JSON, asynchronous (§2.4). A top-up is only "accepted" at first; the result arrives later
/// as a callback signed with a shared secret (D-12, D-23). No callback within the callback timeout → Unknown.
/// </summary>
internal sealed class TopUpNetAdapter(
    IHttpClientFactory clients,
    IOptionsMonitor<TopUpNetOptions> options,
    ILogger<TopUpNetAdapter> logger) : IBillerAdapter, IBillerCallbackReader
{
    public const string SignatureHeader = "X-TopUpNet-Signature";

    private const string Name = "TopUpNet";

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public string BillerCode => "topupnet";

    private HttpClient Client => clients.CreateClient(BillerHttp.ClientName);

    private TopUpNetOptions Options => options.CurrentValue;

    /// <summary>TopUpNet has no bills: the customer enters the amount (D-03), so PayLink never asks.</summary>
    public Task<Result<decimal>> InquireAsync(string accountNumber, CancellationToken cancellationToken) =>
        Task.FromResult<Result<decimal>>(new Error("INQUIRY_NOT_SUPPORTED", "TopUpNet has no bills; enter the amount."));

    public async Task<BillerAnswer> PayAsync(BillerPayment payment, CancellationToken cancellationToken)
    {
        using var response = await Client.PostAsJsonAsync(
            BillerHttp.Path(Options, "topups"),
            new { reference = payment.Reference, phoneNumber = payment.AccountNumber, amount = payment.Amount, callbackUrl = Options.CallbackUrl },
            cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.Accepted:
                return BillerAnswer.Accepted(TimeSpan.FromMinutes(Options.CallbackTimeoutMinutes));
            case HttpStatusCode.BadRequest:
                var refusal = await response.Content.ReadFromJsonAsync<TopUpStatus>(cancellationToken);
                return BillerErrors.Refusal(Name, Options, refusal?.Code, logger);
            default:
                return BillerAnswer.NoAnswer;
        }
    }

    public async Task<BillerAnswer> QueryStatusAsync(string reference, CancellationToken cancellationToken)
    {
        using var response = await Client.GetAsync(BillerHttp.Path(Options, $"topups/{Uri.EscapeDataString(reference)}"), cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return BillerAnswer.NotFound;
        }

        var status = response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<TopUpStatus>(cancellationToken) : null;
        return ToAnswer(status) ?? BillerAnswer.NoAnswer; // PENDING: still no result.
    }

    /// <summary>
    /// GET settlements/{yyyy-MM-dd}: JSON with every top-up of the day and its result; only SUCCESS lines
    /// were paid. 404 when there is no file.
    /// </summary>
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

        var file = await response.Content.ReadFromJsonAsync<TopUpSettlement>(_json, cancellationToken);
        return new SettlementFile(
            BillerCode,
            date,
            (file?.Transactions ?? [])
                .Where(t => t.Status == "SUCCESS")
                .Select(t => new SettlementLine(t.Reference, t.Amount, t.TransactionId))
                .ToList());
    }

    public async Task<Result<BillerCallback>> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var buffer = new MemoryStream();
        await request.Body.CopyToAsync(buffer, cancellationToken);
        var body = buffer.ToArray();

        // Only TopUpNet knows the secret: compare signatures in constant time (D-23).
        var expected = Encoding.UTF8.GetBytes(Sign(Options.CallbackSecret, body));
        var given = Encoding.UTF8.GetBytes(request.Headers[SignatureHeader].ToString());
        if (Options.CallbackSecret.Length == 0 || !CryptographicOperations.FixedTimeEquals(expected, given))
        {
            return Error.Unauthorized("INVALID_SIGNATURE", "The callback is not signed by TopUpNet.");
        }

        TopUpStatus? callback;
        try
        {
            callback = JsonSerializer.Deserialize<TopUpStatus>(body, _json);
        }
        catch (JsonException)
        {
            callback = null;
        }

        return callback is { Reference.Length: > 0 } && ToAnswer(callback) is { } answer
            ? new BillerCallback(callback.Reference, answer)
            : new Error("INVALID_CALLBACK", "A callback needs a reference and a status of SUCCESS or FAILED.", ErrorKind.Validation);
    }

    /// <summary>"sha256=" + the lower-case hex HMAC-SHA256 of the raw body, as TopUpNet signs it.</summary>
    public static string Sign(string secret, byte[] body) =>
        "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body)).ToLowerInvariant();

    private BillerAnswer? ToAnswer(TopUpStatus? status) => status?.Status switch
    {
        "SUCCESS" => BillerAnswer.Confirmed(status.TransactionId),
        "FAILED" => BillerErrors.Refusal(Name, Options, status.Code, logger),
        _ => null,
    };

    private sealed record TopUpStatus(string? Reference, string? Status, string? TransactionId, string? Code);

    private sealed record TopUpSettlement(List<TopUpSettlementLine>? Transactions);

    private sealed record TopUpSettlementLine(string Reference, decimal Amount, string? Status, string? TransactionId);
}
