namespace PayLink.Modules.Payments.Domain;

/// <summary>What a payment is for, as accepted from the customer's Quote (D-03).</summary>
/// <param name="CustomerId">Whose bill it is; limits, velocity and blocks apply to this customer (D-06).</param>
/// <param name="AgentId">The agent who paid at a terminal, or null for an app payment (FR-17).</param>
/// <param name="BillerServiceId">The Biller Catalog service being paid.</param>
/// <param name="BillerCode">The biller, e.g. "electroco"; selects the integration adapter.</param>
/// <param name="AccountNumber">The customer's number at the biller: meter number, phone number...</param>
/// <param name="Amount">Bill amount in EGP, without the fee.</param>
/// <param name="Fee">PayLink service fee locked by the Quote.</param>
public sealed record NewPayment(
    Guid CustomerId,
    Guid? AgentId,
    Guid BillerServiceId,
    string BillerCode,
    string AccountNumber,
    decimal Amount,
    decimal Fee);
