using PayLink.Contracts.Catalog;

namespace PayLink.Modules.Payments.Domain;

/// <summary>
/// What the customer saw before paying: amount, fee, total and expiry (FR-8, D-03). A payment pays exactly
/// its Quote, so the fee is locked (US-3.02 AC4), and a Quote pays at most one payment.
/// </summary>
public sealed class Quote
{
    private Quote()
    {
    }

    public Guid Id { get; private set; }

    public Guid CustomerId { get; private set; }

    public Guid ServiceId { get; private set; }

    public string BillerCode { get; private set; } = string.Empty;

    public string BillerName { get; private set; } = string.Empty;

    public string ServiceName { get; private set; } = string.Empty;

    public BillerCategory Category { get; private set; }

    /// <summary>The customer's number at the biller: the service's first input field.</summary>
    public string AccountNumber { get; private set; } = string.Empty;

    public decimal Amount { get; private set; }

    public decimal Fee { get; private set; }

    public decimal Total { get; private set; }

    /// <summary>The service's range when the Quote was made; a later change applies to new Quotes only (US-2.02 AC3).</summary>
    public decimal ServiceMinAmount { get; private set; }

    public decimal ServiceMaxAmount { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>The agent who asked for it, to pay for the customer from the agent's wallet (US-7.01); null for the customer's own Quote.</summary>
    public Guid? AgentId { get; private set; }

    /// <summary>The payment that used this Quote, once paid.</summary>
    public Guid? PaymentId { get; private set; }

    public static Quote Create(
        Guid customerId,
        CatalogService service,
        string accountNumber,
        decimal amount,
        decimal fee,
        DateTimeOffset now,
        TimeSpan lifetime,
        Guid? agentId = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        return new Quote
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            AgentId = agentId,
            ServiceId = service.ServiceId,
            BillerCode = service.BillerCode,
            BillerName = service.BillerName,
            ServiceName = service.ServiceName,
            Category = service.Category,
            AccountNumber = accountNumber,
            Amount = amount,
            Fee = fee,
            Total = amount + fee,
            ServiceMinAmount = service.MinAmount,
            ServiceMaxAmount = service.MaxAmount,
            CreatedAt = now,
            ExpiresAt = now + lifetime,
        };
    }

    /// <summary>A Quote is valid for quote.ttl_minutes; from that moment on it is expired.</summary>
    public bool IsExpiredAt(DateTimeOffset now) => now >= ExpiresAt;
}
