using System.Collections.Concurrent;

namespace PayLink.MockBillers;

/// <summary>What a mock biller remembers about a payment, by PayLink's reference.</summary>
public sealed record MockPayment(string Reference, string Account, decimal Amount, string Status, string? Receipt, string? Code);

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

    private static string Key(string biller, string reference) => $"{biller}:{reference}";
}
