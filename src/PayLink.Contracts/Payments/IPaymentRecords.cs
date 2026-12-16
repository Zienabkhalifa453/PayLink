namespace PayLink.Contracts.Payments;

/// <summary>
/// Read-only facts about payments that the nightly reconciliation compares with the billers' settlement
/// files (US-10.01). Implemented by the Payments module; it never changes a payment (changes go through
/// IBillerResultSink, like any biller answer).
/// </summary>
public interface IPaymentRecords
{
    /// <summary>The biller's payments created in [<paramref name="from"/>, <paramref name="to"/>), Rejected ones left out (they never reached the biller).</summary>
    Task<IReadOnlyList<PaymentRecord>> ForBillerAsync(
        string billerCode, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);

    /// <summary>The billers that had payments in [<paramref name="from"/>, <paramref name="to"/>): the ones to reconcile.</summary>
    Task<IReadOnlyList<string>> BillersWithPaymentsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);

    /// <summary>
    /// The newest <paramref name="take"/> payments a user made: as the customer, or as the agent who paid (US-1.04, US-7.01).
    /// Rejected ones are included, with their reason (D-34).
    /// </summary>
    Task<IReadOnlyList<PayerPaymentRecord>> ForPayerAsync(Guid userId, int take, CancellationToken cancellationToken = default);
}

/// <param name="Amount">What was sent to the biller (without the fee): what the settlement file should show.</param>
public sealed record PaymentRecord(
    Guid PaymentId, string Reference, string BillerCode, decimal Amount, PaymentRecordStatus Status, DateTimeOffset CreatedAt);

/// <summary>A payment as its customer (or the agent who paid it) sees it in their history.</summary>
/// <param name="Status">The payment's life-cycle state, e.g. Completed, Rejected, Unknown.</param>
public sealed record PayerPaymentRecord(
    Guid PaymentId,
    string Reference,
    Guid CustomerId,
    Guid? AgentId,
    string BillerCode,
    string AccountNumber,
    decimal Amount,
    decimal Fee,
    decimal Total,
    string Status,
    string? FailureCode,
    string? FailureReason,
    DateTimeOffset CreatedAt);

/// <summary>A payment's status as reconciliation sees it.</summary>
public enum PaymentRecordStatus
{
    /// <summary>Initiated, FundsHeld or SentToBiller: the answer may still come.</summary>
    InProgress,
    Unknown,
    Completed,

    /// <summary>Failed or Refunded: the biller refused it and the money went back to the wallet.</summary>
    Refunded,
}
