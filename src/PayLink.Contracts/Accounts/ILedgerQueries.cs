namespace PayLink.Contracts.Accounts;

/// <summary>Read-only view of the ledger for support (US-9.01) and the daily totals (US-10.02). Implemented by the Accounts module.</summary>
public interface ILedgerQueries
{
    /// <summary>Every ledger entry of one payment, in every wallet (customer, agent, biller settlement, fee income), oldest first.</summary>
    Task<IReadOnlyList<PaymentLedgerEntry>> ForPaymentAsync(Guid paymentId, CancellationToken cancellationToken = default);

    /// <summary>Commissions, Reversals and commission clawbacks posted in [<paramref name="from"/>, <paramref name="to"/>).</summary>
    Task<LedgerTotals> TotalsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);
}

/// <param name="WalletOwnerId">The user who owns the wallet, or null for a PayLink system wallet.</param>
/// <param name="Type">Appendix B type: HOLD, RELEASE, CHARGE, FEE_INCOME, COMMISSION...</param>
/// <param name="Bucket">AVAILABLE or HELD.</param>
public sealed record PaymentLedgerEntry(Guid? WalletOwnerId, string Type, string Bucket, decimal Amount, string Reference, DateTimeOffset At);

/// <param name="CommissionsPaid">COMMISSION credited to agent wallets.</param>
/// <param name="Reversals">REVERSAL credited to payers' wallets (US-9.03).</param>
/// <param name="CommissionClawbacks">COMMISSION_REVERSAL taken back from agent wallets (US-9.03).</param>
public sealed record LedgerTotals(decimal CommissionsPaid, decimal Reversals, decimal CommissionClawbacks);
