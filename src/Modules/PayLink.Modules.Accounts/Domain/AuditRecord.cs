namespace PayLink.Modules.Accounts.Domain;

/// <summary>
/// Who did what, to whom, when and why (FR-25, D-22). Like ledger entries, audit records can
/// never be changed or deleted: the database refuses it with AUDIT_IMMUTABLE.
/// </summary>
public sealed class AuditRecord
{
    private AuditRecord()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>The user who acted; null means the SYSTEM.</summary>
    public Guid? ActorId { get; private set; }

    /// <summary>e.g. CUSTOMER_VERIFIED, ACCOUNT_BLOCKED, WALLET_ADJUSTED.</summary>
    public string Action { get; private set; } = string.Empty;

    /// <summary>The user or object acted on.</summary>
    public Guid? SubjectId { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    /// <summary>Extra facts, e.g. the adjusted amount.</summary>
    public string? Details { get; private set; }

    public DateTimeOffset At { get; private set; }

    public static AuditRecord Create(Guid? actorId, string action, Guid? subjectId, string reason, string? details, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        ActorId = actorId,
        Action = action,
        SubjectId = subjectId,
        Reason = reason,
        Details = details,
        At = now,
    };
}
