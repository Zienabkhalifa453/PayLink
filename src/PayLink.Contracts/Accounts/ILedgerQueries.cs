namespace PayLink.Contracts.Accounts;

/// <summary>Read-only view of the ledger for support (US-9.01). Implemented by the Accounts module.</summary>
public interface ILedgerQueries
{
    /// <summary>Every ledger entry of one payment, in every wallet (customer, agent, biller settlement, fee income), oldest first.</summary>
    Task<IReadOnlyList<PaymentLedgerEntry>> ForPaymentAsync(Guid paymentId, CancellationToken cancellationToken = default);
}

/// <param name="WalletOwnerId">The user who owns the wallet, or null for a PayLink system wallet.</param>
/// <param name="Type">Appendix B type: HOLD, RELEASE, CHARGE, FEE_INCOME, COMMISSION...</param>
/// <param name="Bucket">AVAILABLE or HELD.</param>
public sealed record PaymentLedgerEntry(Guid? WalletOwnerId, string Type, string Bucket, decimal Amount, string Reference, DateTimeOffset At);
