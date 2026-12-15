using Microsoft.AspNetCore.Http;
using PayLink.Contracts.Billers;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.BillerIntegration.Adapters;

/// <summary>
/// Adapter pattern: one class per biller turns PayLink's three questions into that biller's protocol and
/// its answers back into <see cref="BillerAnswer"/>. A new biller is a new adapter plus configuration,
/// registered in <see cref="BillerIntegrationModule"/>; nothing else changes (hard case #8, NFR-04).
/// Timeouts and connection errors are handled once, by the gateway, not in each adapter.
/// </summary>
public interface IBillerAdapter
{
    /// <summary>The biller's code in the catalog, e.g. "electroco".</summary>
    string BillerCode { get; }

    /// <summary>How much the customer owes. Fails with BILL_NOT_FOUND or INVALID_INPUT.</summary>
    Task<Result<decimal>> InquireAsync(string accountNumber, CancellationToken cancellationToken);

    Task<BillerAnswer> PayAsync(BillerPayment payment, CancellationToken cancellationToken);

    Task<BillerAnswer> QueryStatusAsync(string reference, CancellationToken cancellationToken);

    /// <summary>
    /// The settlement file for one business day, read from this biller's own format (D-13). Fails with
    /// SETTLEMENT_FILE_MISSING when the biller has no file for that day (yet).
    /// </summary>
    Task<Result<SettlementFile>> GetSettlementAsync(DateOnly date, CancellationToken cancellationToken);
}

/// <summary>A biller that sends results to PayLink on its own (D-12), e.g. TopUpNet.</summary>
public interface IBillerCallbackReader
{
    string BillerCode { get; }

    /// <summary>Checks who sent the callback (signature) and reads it. Fails with INVALID_SIGNATURE or INVALID_CALLBACK.</summary>
    Task<Result<BillerCallback>> ReadAsync(HttpRequest request, CancellationToken cancellationToken);
}

public sealed record BillerCallback(string Reference, BillerAnswer Answer);
