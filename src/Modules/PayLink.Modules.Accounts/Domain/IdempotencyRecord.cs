namespace PayLink.Modules.Accounts.Domain;

/// <summary>
/// Remembers a money-moving request by its Idempotency-Key (FR-10, D-08), per actor, for 24 hours.
/// A repeat with the same body gets the stored response and moves no money; a repeat with a
/// different body is refused with IDEMPOTENCY_KEY_REUSED.
/// </summary>
public sealed class IdempotencyRecord
{
    private IdempotencyRecord()
    {
    }

    public Guid ActorId { get; private set; }

    public string Key { get; private set; } = string.Empty;

    /// <summary>SHA-256 of what the request asked for, to detect a key reused for something else.</summary>
    public string RequestHash { get; private set; } = string.Empty;

    /// <summary>The JSON response of the first request; null only inside its own transaction.</summary>
    public string? Response { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static IdempotencyRecord Start(Guid actorId, string key, string requestHash, DateTimeOffset now) => new()
    {
        ActorId = actorId,
        Key = key,
        RequestHash = requestHash,
        CreatedAt = now,
    };

    public void Complete(string response) => Response = response;
}
