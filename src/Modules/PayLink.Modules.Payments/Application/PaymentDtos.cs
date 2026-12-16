using PayLink.Contracts.Catalog;
using PayLink.Modules.Payments.Domain;

namespace PayLink.Modules.Payments.Application;

/// <param name="Fields">The service's input fields by key, e.g. { "meterNumber": "01234567890" }.</param>
/// <param name="Amount">Only for services where the customer enters the amount (mobile top-up, D-03).</param>
/// <param name="CustomerPhone">Agents only: the registered customer whose bill the agent pays (US-7.01, D-06).</param>
public sealed record QuoteRequest(Guid? ServiceId, IReadOnlyDictionary<string, string?>? Fields, decimal? Amount = null, string? CustomerPhone = null);

public sealed record QuoteView(
    Guid QuoteId,
    Guid ServiceId,
    string BillerCode,
    string BillerName,
    string ServiceName,
    BillerCategory Category,
    string AccountNumber,
    decimal Amount,
    decimal Fee,
    decimal Total,
    string Currency,
    DateTimeOffset ExpiresAt);

/// <summary>Pay exactly this Quote (D-03). The Idempotency-Key travels in the header.</summary>
public sealed record PayRequest(Guid? QuoteId);

public sealed record PaymentView(
    Guid PaymentId,
    Guid CustomerId,
    string Reference,
    PaymentStatus Status,
    string Message,
    string BillerCode,
    string AccountNumber,
    decimal Amount,
    decimal Fee,
    decimal Total,
    string? FailureCode,
    string? FailureReason,
    string? BillerReference,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<PaymentStatusChange> History)
{
    /// <summary>The agent who paid at a terminal (US-7.01), or null for an app payment.</summary>
    public Guid? AgentId { get; init; }

    /// <summary>Did not go through: no money was taken, or it was returned.</summary>
    public bool Failed => Status is PaymentStatus.Rejected or PaymentStatus.Failed or PaymentStatus.Refunded;

    public static PaymentView Of(Payment payment)
    {
        ArgumentNullException.ThrowIfNull(payment);
        return new PaymentView(
            payment.Id,
            payment.CustomerId,
            payment.Reference,
            payment.Status,
            MessageFor(payment),
            payment.BillerCode,
            payment.AccountNumber,
            payment.Amount,
            payment.Fee,
            payment.Total,
            payment.FailureCode,
            payment.FailureReason,
            payment.BillerReference,
            payment.CreatedAt,
            payment.UpdatedAt,
            payment.History.OrderBy(h => h.At).ToList())
        {
            AgentId = payment.AgentId,
        };
    }

    private static string MessageFor(Payment payment) => payment.Status switch
    {
        PaymentStatus.Completed => "Your payment is complete.",
        PaymentStatus.Rejected => payment.FailureReason ?? "The payment was refused. No money was taken.",
        PaymentStatus.Failed or PaymentStatus.Refunded =>
            $"{payment.FailureReason ?? "The biller refused the payment."} Your money was returned to your wallet.",

        // Initiated, FundsHeld, SentToBiller, Unknown (hard case #2): the customer must not pay again.
        _ => "Your payment is being processed. Please do not pay again: we will tell you the result.",
    };
}
