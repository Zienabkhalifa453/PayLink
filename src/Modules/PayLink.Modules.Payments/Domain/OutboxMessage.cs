using PayLink.SharedKernel.Messaging;

namespace PayLink.Modules.Payments.Domain;

/// <summary>RED STUB (step 11): an integration event waiting in the outbox.</summary>
public sealed class OutboxMessage
{
    public const int MaxErrorLength = 1000;

    private OutboxMessage()
    {
    }

    public long Id { get; private set; }

    public Guid EventId { get; private set; }

    public string Type { get; private set; } = "";

    public string Payload { get; private set; } = "";

    public DateTimeOffset OccurredAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public int Attempts { get; private set; }

    public string? LastError { get; private set; }

    public static OutboxMessage From(IIntegrationEvent integrationEvent, DateTimeOffset now) => throw new NotImplementedException();

    public static OutboxMessage Raw(Guid eventId, string type, string payload, DateTimeOffset now) => throw new NotImplementedException();

    public IIntegrationEvent Read() => throw new NotImplementedException();

    public void MarkPublished(DateTimeOffset now) => throw new NotImplementedException();

    public void RecordFailure(string error) => throw new NotImplementedException();

    public bool IsParked(int maxAttempts) => throw new NotImplementedException();
}
