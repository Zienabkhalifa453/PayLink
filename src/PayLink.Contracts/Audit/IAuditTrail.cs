namespace PayLink.Contracts.Audit;

/// <summary>
/// The audit trail of FR-25: who did what, to what, when and why (D-22). Implemented by the
/// Accounts module, which stores it append-only; other modules record their admin actions here.
/// </summary>
public interface IAuditTrail
{
    Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken = default);
}

/// <param name="ActorId">The user who acted, or null for the system.</param>
/// <param name="Action">What happened, e.g. BILLER_ADDED.</param>
/// <param name="SubjectId">What it happened to, e.g. the biller's id.</param>
/// <param name="Reason">Why, as given by the actor.</param>
/// <param name="Details">Optional extra facts, e.g. the old and new values.</param>
public sealed record AuditEntry(Guid? ActorId, string Action, Guid? SubjectId, string Reason, string? Details = null);
