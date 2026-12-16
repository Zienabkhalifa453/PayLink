using PayLink.Contracts.Billers;
using PayLink.Modules.BillerIntegration.Adapters;
using PayLink.SharedKernel.Results;

namespace PayLink.Api.IntegrationTests.Infrastructure;

/// <summary>
/// A biller that exists only in the tests, plugged in like a real one: an adapter, then an admin adds
/// it to the catalog (hard case #8). Subscriber numbers have 6 digits: the last 5 are the bill in
/// piasters ("007500" owes 75.00), and a first digit 9 means the connection is refused at payment (D-09).
/// </summary>
internal sealed class TestBillerAdapter(string billerCode) : IBillerAdapter
{
    public const string NetLink = "netlink";

    public const string QuietCo = "quietco";

    public string BillerCode => billerCode;

    public static decimal AmountOf(string subscriber) => int.Parse(subscriber[1..], System.Globalization.CultureInfo.InvariantCulture) / 100m;

    public Task<Result<decimal>> InquireAsync(string accountNumber, CancellationToken cancellationToken) =>
        Task.FromResult<Result<decimal>>(AmountOf(accountNumber));

    public Task<BillerAnswer> PayAsync(BillerPayment payment, CancellationToken cancellationToken) =>
        payment.AccountNumber.StartsWith('9')
            ? throw new HttpRequestException(HttpRequestError.ConnectionError, "Connection refused (test biller).")
            : Task.FromResult(BillerAnswer.Confirmed($"{billerCode.ToUpperInvariant()}-{payment.Reference}"));

    /// <summary>NetLink and QuietCo send no settlement files: their runs end with FILE_MISSING once the file is due.</summary>
    public Task<Result<SettlementFile>> GetSettlementAsync(DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult<Result<SettlementFile>>(Error.NotFound("SETTLEMENT_FILE_MISSING", $"{billerCode} sends no settlement files."));

    public Task<BillerAnswer> QueryStatusAsync(string reference, CancellationToken cancellationToken) =>
        Task.FromResult(BillerAnswer.NotFound);
}
