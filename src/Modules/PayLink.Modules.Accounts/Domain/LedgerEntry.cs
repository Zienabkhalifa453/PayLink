namespace PayLink.Modules.Accounts.Domain;

/// <summary>
/// One money movement on one wallet (FR-5). Entries are never changed or deleted: the database
/// refuses it with LEDGER_IMMUTABLE, and a mistake is corrected with a new ADJUSTMENT entry (US-1.07).
/// The entries of one <see cref="TransactionId"/> always sum to 0.
/// </summary>
public sealed class LedgerEntry
{
    private LedgerEntry()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Groups the entries of one movement, e.g. the two sides of a top-up.</summary>
    public Guid TransactionId { get; private set; }

    public Guid WalletId { get; private set; }

    public BalanceBucket Bucket { get; private set; }

    public LedgerEntryType Type { get; private set; }

    /// <summary>Positive adds to the bucket, negative takes from it.</summary>
    public decimal Amount { get; private set; }

    public Guid? PaymentId { get; private set; }

    /// <summary>Business reference: the payment reference (PL-...) or top-up reference (TU-...).</summary>
    public string Reference { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    internal static LedgerEntry Create(
        Guid transactionId,
        Guid walletId,
        BalanceBucket bucket,
        LedgerEntryType type,
        decimal amount,
        Guid? paymentId,
        string reference,
        DateTimeOffset now) => new()
        {
            Id = Guid.NewGuid(),
            TransactionId = transactionId,
            WalletId = walletId,
            Bucket = bucket,
            Type = type,
            Amount = amount,
            PaymentId = paymentId,
            Reference = reference,
            CreatedAt = now,
        };
}

/// <summary>A wallet has two balances: what the user can spend, and what is held for payments in progress (§2.3).</summary>
public enum BalanceBucket
{
    Available,
    Held,
}

/// <summary>Entry types of requirements Appendix B.</summary>
public enum LedgerEntryType
{
    TopUp,
    Hold,
    Release,
    Charge,
    FeeIncome,
    Commission,
    CommissionReversal,
    Reversal,
    Adjustment,
}
