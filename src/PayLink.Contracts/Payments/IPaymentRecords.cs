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
}

/// <param name="Amount">What was sent to the biller (without the fee): what the settlement file should show.</param>
public sealed record PaymentRecord(
    Guid PaymentId, string Reference, string BillerCode, decimal Amount, PaymentRecordStatus Status, DateTimeOffset CreatedAt);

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
