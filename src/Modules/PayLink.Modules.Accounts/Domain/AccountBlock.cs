namespace PayLink.Modules.Accounts.Domain;

/// <summary>
/// A MANUAL block set by a support employee (FR-21). While active it stops new payments and
/// top-ups; login and balance still work (D-18). Lifting it keeps the row as history.
/// </summary>
public sealed class AccountBlock
{
    private AccountBlock()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public Guid BlockedBy { get; private set; }

    public DateTimeOffset BlockedAt { get; private set; }

    public Guid? LiftedBy { get; private set; }

    public DateTimeOffset? LiftedAt { get; private set; }

    public string? LiftReason { get; private set; }

    public bool IsActive => LiftedAt is null;

    public static AccountBlock Place(Guid userId, Guid blockedBy, string reason, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        Reason = reason,
        BlockedBy = blockedBy,
        BlockedAt = now,
    };

    public void Lift(Guid liftedBy, string reason, DateTimeOffset now)
    {
        LiftedBy = liftedBy;
        LiftReason = reason;
        LiftedAt = now;
    }
}
