using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Fraud.Application;
using PayLink.Modules.Fraud.Domain;

namespace PayLink.Modules.Fraud.Infrastructure;

/// <summary>VELOCITY blocks in fraud_velocity_blocks. Payments are checked one at a time per customer (payer lock), so no race here.</summary>
internal sealed class VelocityBlockStore(FraudDbContext db) : IVelocityBlocks
{
    public Task<DateTimeOffset?> ActiveUntilAsync(Guid customerId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.VelocityBlocks.AsNoTracking()
            .Where(b => b.CustomerId == customerId && b.BlockedUntil > now)
            .MaxAsync(b => (DateTimeOffset?)b.BlockedUntil, cancellationToken);

    public async Task BlockAsync(Guid customerId, DateTimeOffset until, DateTimeOffset now, CancellationToken cancellationToken)
    {
        db.VelocityBlocks.Add(VelocityBlock.Start(customerId, until, now));
        await db.SaveChangesAsync(cancellationToken);
    }
}
