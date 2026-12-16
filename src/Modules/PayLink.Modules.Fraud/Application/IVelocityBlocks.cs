namespace PayLink.Modules.Fraud.Application;

/// <summary>Where VELOCITY blocks are kept (D-14). Separate from support's MANUAL block, which Accounts owns.</summary>
internal interface IVelocityBlocks
{
    /// <summary>The end of the customer's active block, or null when there is none. A block ends exactly at its end time.</summary>
    Task<DateTimeOffset?> ActiveUntilAsync(Guid customerId, DateTimeOffset now, CancellationToken cancellationToken);

    Task BlockAsync(Guid customerId, DateTimeOffset until, DateTimeOffset now, CancellationToken cancellationToken);
}
