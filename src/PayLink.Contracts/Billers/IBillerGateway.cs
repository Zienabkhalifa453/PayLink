using PayLink.SharedKernel.Results;

namespace PayLink.Contracts.Billers;

/// <summary>
/// The one door to the billers, implemented by the Biller Integration module. Each biller's protocol
/// (REST, SOAP-style XML, callbacks), timeouts and error codes stay behind it (§2.4, NFR-04):
/// callers only see the answers below.
/// </summary>
public interface IBillerGateway
{
    /// <summary>An integration exists for this biller, so it may be enabled (US-5.04 AC2).</summary>
    bool HasIntegration(string billerCode);

    /// <summary>
    /// Asks the biller how much the customer owes (FR-8). Fails with BILL_NOT_FOUND, or BILLER_UNAVAILABLE
    /// when the biller does not answer within billers.timeout.live_seconds (D-35).
    /// </summary>
    Task<Result<decimal>> InquireAsync(string billerCode, string accountNumber, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends a payment and waits at most billers.timeout.live_seconds. Without an answer by then it returns
    /// <see cref="BillerAnswerKind.NoAnswer"/> but keeps listening: if the biller answers later,
    /// <paramref name="onLateAnswer"/> receives that answer (D-32).
    /// </summary>
    Task<BillerAnswer> SendPaymentAsync(
        BillerPayment payment,
        Func<BillerAnswer, Task> onLateAnswer,
        CancellationToken cancellationToken = default);

    /// <summary>Asks the biller what happened to a payment, by its reference. Never sends the payment again (D-31).</summary>
    Task<BillerAnswer> QueryStatusAsync(string billerCode, string reference, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetches the biller's settlement file for one business day (US-10.01, D-13): the payments the biller
    /// says it received. Each biller has its own file format; the adapter reads it. Fails with
    /// SETTLEMENT_FILE_MISSING when the biller has no file for that day (yet), or BILLER_UNAVAILABLE.
    /// </summary>
    Task<Result<SettlementFile>> GetSettlementAsync(string billerCode, DateOnly date, CancellationToken cancellationToken = default);
}

/// <summary>A biller's settlement file, already read from its format into PayLink terms.</summary>
public sealed record SettlementFile(string BillerCode, DateOnly Date, IReadOnlyList<SettlementLine> Lines);

/// <param name="Reference">PayLink's payment reference, as sent to the biller.</param>
/// <param name="Amount">The amount the biller received (the bill amount, without PayLink's fee).</param>
public sealed record SettlementLine(string Reference, decimal Amount, string? BillerReference);

/// <param name="Reference">PayLink's unique payment reference; billers use it to spot duplicates.</param>
/// <param name="AccountNumber">The customer's number at the biller: meter, account or phone number.</param>
public sealed record BillerPayment(string BillerCode, string Reference, string AccountNumber, decimal Amount);

public enum BillerAnswerKind
{
    /// <summary>The biller took the payment.</summary>
    Confirmed,

    /// <summary>The biller refused it, or could not even be reached (D-09): it definitely did not take it.</summary>
    Refused,

    /// <summary>The biller accepted the request and will send the result later (TopUpNet callback, D-12).</summary>
    Accepted,

    /// <summary>No answer in time: the biller may or may not have the payment (§2.5 Unknown).</summary>
    NoAnswer,

    /// <summary>A status inquiry found no such payment at the biller.</summary>
    NotFound,
}

/// <summary>A biller's answer, already translated from its protocol into PayLink terms.</summary>
public sealed record BillerAnswer(BillerAnswerKind Kind)
{
    /// <summary>The biller's own reference (receipt or transaction number), when it confirms.</summary>
    public string? BillerReference { get; init; }

    /// <summary>For a refusal: PayLink's code, e.g. ACCOUNT_CLOSED, or BILLER_REFUSED for a code PayLink does not know (US-5.02).</summary>
    public string? FailureCode { get; init; }

    /// <summary>For a refusal: the clear reason shown to the customer.</summary>
    public string? FailureReason { get; init; }

    /// <summary>The biller's original error code, kept for support and the logs.</summary>
    public string? RawCode { get; init; }

    /// <summary>For <see cref="BillerAnswerKind.Accepted"/>: how long to wait for the result before the payment is Unknown (D-12).</summary>
    public TimeSpan? ResultExpectedWithin { get; init; }

    public static BillerAnswer Confirmed(string? billerReference) => new(BillerAnswerKind.Confirmed) { BillerReference = billerReference };

    public static BillerAnswer Refused(string failureCode, string failureReason, string? rawCode = null) =>
        new(BillerAnswerKind.Refused) { FailureCode = failureCode, FailureReason = failureReason, RawCode = rawCode };

    public static BillerAnswer Accepted(TimeSpan resultExpectedWithin) =>
        new(BillerAnswerKind.Accepted) { ResultExpectedWithin = resultExpectedWithin };

    public static readonly BillerAnswer NoAnswer = new(BillerAnswerKind.NoAnswer);

    public static readonly BillerAnswer NotFound = new(BillerAnswerKind.NotFound);
}
