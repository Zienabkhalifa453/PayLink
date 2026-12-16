using PayLink.SharedKernel;

namespace PayLink.Modules.Accounts.Domain;

/// <summary>
/// An EGP account. It stores no balance: the balance is always the sum of its ledger entries (FR-5).
/// User wallets have an owner; PayLink's own system wallets have a code instead (see <see cref="SystemWallets"/>).
/// </summary>
public sealed class Wallet
{
    private Wallet()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>The customer or agent; null for a system wallet.</summary>
    public Guid? OwnerId { get; private set; }

    /// <summary>e.g. FEE_INCOME; null for a user wallet.</summary>
    public string? SystemCode { get; private set; }

    public string Currency { get; private set; } = Money.Currency;

    public DateTimeOffset CreatedAt { get; private set; }

    public static Wallet For(Guid ownerId, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        OwnerId = ownerId,
        CreatedAt = now,
    };
}

/// <summary>
/// PayLink's own accounts, the other side of every user movement, so the whole ledger always sums to 0:
/// money only moves, it is never created or lost.
/// </summary>
public static class SystemWallets
{
    /// <summary>Card top-ups come in through here (the simulated card acquirer).</summary>
    public static readonly Guid CardClearing = new("00000000-0000-0000-0000-00000000c001");

    /// <summary>PayLink's service fees; agent commissions are paid out of it (D-05).</summary>
    public static readonly Guid FeeIncome = new("00000000-0000-0000-0000-00000000c002");

    /// <summary>Bill amounts PayLink owes the billers until settlement.</summary>
    public static readonly Guid BillerSettlement = new("00000000-0000-0000-0000-00000000c003");

    /// <summary>The other side of support corrections (ADJUSTMENT, D-13).</summary>
    public static readonly Guid Adjustments = new("00000000-0000-0000-0000-00000000c004");

    public static IReadOnlyList<(Guid Id, string Code)> All { get; } =
    [
        (CardClearing, "CARD_CLEARING"),
        (FeeIncome, "FEE_INCOME"),
        (BillerSettlement, "BILLER_SETTLEMENT"),
        (Adjustments, "ADJUSTMENTS"),
    ];
}
