namespace PayLink.Modules.Fraud.Domain;

/// <summary>
/// D-14: a customer made too many payments in a short time, so payments are paused until <see cref="BlockedUntil"/>.
/// Rows are never changed or deleted: a block simply runs out, and the history stays for support.
/// </summary>
public sealed class VelocityBlock
{
    private VelocityBlock()
    {
    }

    public Guid Id { get; private set; }

    public Guid CustomerId { get; private set; }

    public DateTimeOffset BlockedUntil { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static VelocityBlock Start(Guid customerId, DateTimeOffset until, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        CustomerId = customerId,
        BlockedUntil = until,
        CreatedAt = now,
    };

    /// <summary>The block ends exactly at its end time.</summary>
    public bool IsActiveAt(DateTimeOffset now) => now < BlockedUntil;
}
