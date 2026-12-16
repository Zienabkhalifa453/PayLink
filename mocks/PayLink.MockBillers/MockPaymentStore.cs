using System.Collections.Concurrent;

namespace PayLink.MockBillers;

/// <summary>What a mock biller remembers about a payment, by PayLink's reference.</summary>
public sealed record MockPayment(string Reference, string Account, decimal Amount, string Status, string? Receipt, string? Code)
{
    /// <summary>When the biller recorded it: its settlement file for a (UTC) day lists that day's payments.</summary>
    public DateTimeOffset RecordedAt { get; init; } = DateTimeOffset.UtcNow;

    public DateOnly Day => DateOnly.FromDateTime(RecordedAt.UtcDateTime);

    /// <summary>The API version the payment came in on: v1, or v2 (ElectroCo, US-5.05).</summary>
    public string ApiVersion { get; init; } = "v1";

    /// <summary>The amount exactly as the request carried it: pounds in v1, piasters in ElectroCo v2. Null when not recorded.</summary>
    public decimal? ReceivedAmount { get; init; }
}

/// <summary>
/// The mocks' memory of payments. A biller records a payment before it answers, so a payment whose
/// answer was lost (timeout) is still found by a status inquiry, like at a real biller.
/// </summary>
public sealed class MockPaymentStore
{
    private readonly ConcurrentDictionary<string, MockPayment> _payments = new(StringComparer.Ordinal);

    /// <summary>Records the payment once: a repeated reference returns the first record (billers spot duplicates).</summary>
    public MockPayment Record(string biller, MockPayment payment) =>
        _payments.GetOrAdd(Key(biller, payment.Reference), payment);

    public MockPayment? Find(string biller, string reference) =>
        _payments.TryGetValue(Key(biller, reference), out var payment) ? payment : null;

    public void Update(string biller, MockPayment payment) => _payments[Key(biller, payment.Reference)] = payment;

    /// <summary>The biller's payments recorded on a (UTC) day, oldest first: what its settlement file is built from.</summary>
    public IReadOnlyList<MockPayment> RecordedOn(string biller, DateOnly day) =>
        _payments
            .Where(p => p.Key.StartsWith(biller + ":", StringComparison.Ordinal) && p.Value.Day == day)
            .Select(p => p.Value)
            .OrderBy(p => p.RecordedAt)
            .ToList();

    private static string Key(string biller, string reference) => $"{biller}:{reference}";
}
