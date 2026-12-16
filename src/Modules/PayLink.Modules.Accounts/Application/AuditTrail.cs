using PayLink.Contracts.Audit;
using PayLink.Modules.Accounts.Domain;
using PayLink.Modules.Accounts.Infrastructure;

namespace PayLink.Modules.Accounts.Application;

/// <summary>Stores other modules' audit entries in the same append-only audit trail (FR-25), through <see cref="IAuditTrail"/>.</summary>
internal sealed class AuditTrail(AccountsDbContext db, TimeProvider clock) : IAuditTrail
{
    public async Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        db.AuditRecords.Add(AuditRecord.Create(
            entry.ActorId, entry.Action, entry.SubjectId, entry.Reason, entry.Details, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
    }
}
