using PayLink.SharedKernel.Messaging;

namespace PayLink.SharedKernel.Tests;

/// <summary>
/// ADR-004: an event saved in the outbox must come back exactly as it was published, the same EventId
/// included, because consumers use that id to ignore an event they already handled.
/// </summary>
public sealed class IntegrationEventSerializerTests
{
    [Fact]
    public void An_event_comes_back_with_the_same_id_time_and_fields()
    {
        var published = new BillPaid("PL-20261216-ABC", 352.50m, ["sms", "push"])
        {
            OccurredAt = new DateTimeOffset(2026, 12, 16, 9, 30, 0, TimeSpan.Zero),
        };

        var stored = IntegrationEventSerializer.Serialize(published);
        var read = Assert.IsType<BillPaid>(IntegrationEventSerializer.Deserialize(stored.Type, stored.Payload));

        Assert.Equal(published.EventId, read.EventId);
        Assert.Equal(published.OccurredAt, read.OccurredAt);
        Assert.Equal("PL-20261216-ABC", read.Reference);
        Assert.Equal(352.50m, read.Total);
        Assert.Equal(["sms", "push"], read.Channels);
    }

    [Fact]
    public void The_type_name_has_no_version_so_a_new_build_can_still_read_old_rows()
    {
        var stored = IntegrationEventSerializer.Serialize(new BillPaid("PL-1", 1m, []));

        Assert.Equal($"{typeof(BillPaid).FullName}, {typeof(BillPaid).Assembly.GetName().Name}", stored.Type);
    }

    [Fact]
    public void An_unknown_type_is_refused()
    {
        var error = Assert.Throws<IntegrationEventFormatException>(
            () => IntegrationEventSerializer.Deserialize("PayLink.Contracts.Payments.NoSuchEvent, PayLink.Contracts", "{}"));

        Assert.Contains("NoSuchEvent", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_type_that_is_not_an_integration_event_is_refused()
    {
        // A stored row must never make PayLink create an arbitrary .NET type.
        Assert.Throws<IntegrationEventFormatException>(
            () => IntegrationEventSerializer.Deserialize(typeof(Uri).AssemblyQualifiedName!, "\"https://example.com\""));
    }

    [Fact]
    public void A_damaged_payload_is_refused()
    {
        var stored = IntegrationEventSerializer.Serialize(new BillPaid("PL-1", 1m, []));

        Assert.Throws<IntegrationEventFormatException>(() => IntegrationEventSerializer.Deserialize(stored.Type, "{ not json"));
    }

    public sealed record BillPaid(string Reference, decimal Total, string[] Channels) : IntegrationEvent;
}
