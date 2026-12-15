using PayLink.Modules.Fraud.Application;

namespace PayLink.Modules.Fraud.Infrastructure;

/// <summary>RED (step 8): not stored yet.</summary>
internal sealed class VelocityBlockStore : IVelocityBlocks
{
    public Task<DateTimeOffset?> ActiveUntilAsync(Guid customerId, DateTimeOffset now, CancellationToken cancellationToken) =>
        throw new NotImplementedException();

    public Task BlockAsync(Guid customerId, DateTimeOffset until, DateTimeOffset now, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
