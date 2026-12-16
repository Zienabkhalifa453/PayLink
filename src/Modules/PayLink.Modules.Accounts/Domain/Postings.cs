namespace PayLink.Modules.Accounts.Domain;

/// <summary>
/// Double-entry bookkeeping: every money movement is a set of entries that sums to 0.
/// These functions only build the entries; the services save them in one database transaction.
/// </summary>
public static class Postings
{
    /// <summary>Card top-up: the wallet gains, the card clearing account gives. No fee (D-07).</summary>
    public static IReadOnlyList<LedgerEntry> CardTopUp(Guid walletId, decimal amount, string reference, DateTimeOffset now) =>
        new Journal(reference, null, now)
            .Add(walletId, BalanceBucket.Available, LedgerEntryType.TopUp, amount)
            .Add(SystemWallets.CardClearing, BalanceBucket.Available, LedgerEntryType.TopUp, -amount)
            .Entries;

    /// <summary>Cash at an agent: the agent's wallet pays, the customer's gains. No fee, no commission (D-07).</summary>
    public static IReadOnlyList<LedgerEntry> AgentCashTopUp(
        Guid agentWalletId, Guid customerWalletId, decimal amount, string reference, DateTimeOffset now) =>
        new Journal(reference, null, now)
            .Add(agentWalletId, BalanceBucket.Available, LedgerEntryType.TopUp, -amount)
            .Add(customerWalletId, BalanceBucket.Available, LedgerEntryType.TopUp, amount)
            .Entries;

    /// <summary>Hold: amount + fee move from available to held, inside the same wallet (§2.3).</summary>
    public static IReadOnlyList<LedgerEntry> Hold(
        Guid walletId, Guid paymentId, decimal amount, string reference, DateTimeOffset now) =>
        new Journal(reference, paymentId, now)
            .Add(walletId, BalanceBucket.Available, LedgerEntryType.Hold, -amount)
            .Add(walletId, BalanceBucket.Held, LedgerEntryType.Hold, amount)
            .Entries;

    /// <summary>Release after a failed payment: held goes back to available (D-10).</summary>
    public static IReadOnlyList<LedgerEntry> Release(
        Guid walletId, Guid paymentId, decimal amount, string reference, DateTimeOffset now) =>
        new Journal(reference, paymentId, now)
            .Add(walletId, BalanceBucket.Held, LedgerEntryType.Release, -amount)
            .Add(walletId, BalanceBucket.Available, LedgerEntryType.Release, amount)
            .Entries;

    /// <summary>
    /// Capture after a completed payment: the held amount + fee leave the payer's wallet; the bill amount
    /// goes to the biller settlement account and the fee to PayLink's fee income. The agent's commission
    /// is paid out of the fee income (D-05).
    /// </summary>
    public static IReadOnlyList<LedgerEntry> Capture(
        Guid payerWalletId,
        Guid paymentId,
        decimal amount,
        decimal fee,
        Guid? agentWalletId,
        decimal commission,
        string reference,
        DateTimeOffset now)
    {
        var journal = new Journal(reference, paymentId, now)
            .Add(payerWalletId, BalanceBucket.Held, LedgerEntryType.Charge, -(amount + fee))
            .Add(SystemWallets.BillerSettlement, BalanceBucket.Available, LedgerEntryType.Charge, amount)
            .Add(SystemWallets.FeeIncome, BalanceBucket.Available, LedgerEntryType.FeeIncome, fee);

        if (agentWalletId is { } agent)
        {
            journal
                .Add(SystemWallets.FeeIncome, BalanceBucket.Available, LedgerEntryType.Commission, -commission)
                .Add(agent, BalanceBucket.Available, LedgerEntryType.Commission, commission);
        }

        return journal.Entries;
    }

    /// <summary>
    /// Approved Reversal (D-11): PayLink's adjustments account pays the customer back; no biller is involved.
    /// The agent's commission, if any, goes back to fee income.
    /// </summary>
    public static IReadOnlyList<LedgerEntry> Reversal(
        Guid customerWalletId,
        Guid paymentId,
        decimal credit,
        Guid? agentWalletId,
        decimal commission,
        string reference,
        DateTimeOffset now)
    {
        var journal = new Journal(reference, paymentId, now)
            .Add(customerWalletId, BalanceBucket.Available, LedgerEntryType.Reversal, credit)
            .Add(SystemWallets.Adjustments, BalanceBucket.Available, LedgerEntryType.Reversal, -credit);

        if (agentWalletId is { } agent)
        {
            journal
                .Add(agent, BalanceBucket.Available, LedgerEntryType.CommissionReversal, -commission)
                .Add(SystemWallets.FeeIncome, BalanceBucket.Available, LedgerEntryType.CommissionReversal, commission);
        }

        return journal.Entries;
    }

    /// <summary>Support correction (D-13): positive credits the wallet, negative debits it.</summary>
    public static IReadOnlyList<LedgerEntry> Adjustment(Guid walletId, decimal amount, string reference, DateTimeOffset now) =>
        new Journal(reference, null, now)
            .Add(walletId, BalanceBucket.Available, LedgerEntryType.Adjustment, amount)
            .Add(SystemWallets.Adjustments, BalanceBucket.Available, LedgerEntryType.Adjustment, -amount)
            .Entries;

    /// <summary>Collects the entries of one transaction. Zero amounts (e.g. a 0-fee promotion) are left out.</summary>
    private sealed class Journal(string reference, Guid? paymentId, DateTimeOffset now)
    {
        private readonly Guid _transactionId = Guid.NewGuid();
        private readonly List<LedgerEntry> _entries = [];

        public IReadOnlyList<LedgerEntry> Entries => _entries;

        public Journal Add(Guid walletId, BalanceBucket bucket, LedgerEntryType type, decimal amount)
        {
            if (amount != 0m)
            {
                _entries.Add(LedgerEntry.Create(_transactionId, walletId, bucket, type, amount, paymentId, reference, now));
            }

            return this;
        }
    }
}
