namespace PayLink.Modules.Accounts.Domain;

/// <summary>
/// The money held for one payment (one per payment). Active until the payment completes
/// (Captured) or fails (Released). Lets a repeated release or capture be recognised and ignored.
/// </summary>
public sealed class Hold
{
    private Hold()
    {
    }

    public Guid Id { get; private set; }

    public Guid WalletId { get; private set; }

    public Guid PaymentId { get; private set; }

    /// <summary>Amount + fee.</summary>
    public decimal Amount { get; private set; }

    public HoldStatus Status { get; private set; }

    public string Reference { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public static Hold Place(Guid walletId, Guid paymentId, decimal amount, string reference, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        WalletId = walletId,
        PaymentId = paymentId,
        Amount = amount,
        Status = HoldStatus.Active,
        Reference = reference,
        CreatedAt = now,
    };

    public void Release(DateTimeOffset now) => Close(HoldStatus.Released, now);

    public void Capture(DateTimeOffset now) => Close(HoldStatus.Captured, now);

    private void Close(HoldStatus status, DateTimeOffset now)
    {
        if (Status != HoldStatus.Active)
        {
            throw new InvalidOperationException($"Hold {Id} is already {Status}.");
        }

        Status = status;
        ClosedAt = now;
    }
}

public enum HoldStatus
{
    Active,
    Released,
    Captured,
}
