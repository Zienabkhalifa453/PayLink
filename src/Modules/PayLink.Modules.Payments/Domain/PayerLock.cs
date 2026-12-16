namespace PayLink.Modules.Payments.Domain;

/// <summary>
/// One row per paying customer, locked (SELECT ... FOR UPDATE) while a payment runs its fraud checks and hold.
/// Two payments of one customer therefore check the daily limit one after the other (US-4.07 AC2).
/// </summary>
public sealed class PayerLock
{
    private PayerLock()
    {
    }

    public Guid CustomerId { get; private set; }
}
