using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Payments.Domain;

/// <summary>The Payment Processing module's business errors (§4 error codes).</summary>
public static class PaymentErrors
{
    public static readonly Error IdempotencyKeyMissing = new(
        "IDEMPOTENCY_KEY_MISSING",
        "Send an Idempotency-Key header with every request that moves money.",
        ErrorKind.Validation);

    public static readonly Error IdempotencyKeyReused = Error.Conflict(
        "IDEMPOTENCY_KEY_REUSED",
        "This Idempotency-Key was already used for a different payment.");

    public static readonly Error ServiceNotFound = Error.NotFound("SERVICE_NOT_FOUND", "There is no such service.");

    public static readonly Error BillerDisabled =
        new("BILLER_DISABLED", "This biller is not available at the moment. No money was taken.");

    public static readonly Error QuoteNotFound = Error.NotFound("QUOTE_NOT_FOUND", "There is no such quote.");

    public static readonly Error QuoteAlreadyUsed =
        Error.Conflict("QUOTE_ALREADY_USED", "This quote was already paid. Ask for a new quote.");

    public static readonly Error QuoteExpired =
        new("QUOTE_EXPIRED", "This quote has expired. Ask for a new quote. No money was taken.");

    public static readonly Error CustomerNotFound =
        Error.NotFound("CUSTOMER_NOT_FOUND", "No customer is registered with this phone number. Agents pay only for registered customers.");

    public static readonly Error AccountNotFound = Error.NotFound("ACCOUNT_NOT_FOUND", "There is no such account.");

    /// <summary>The request stopped before the payment reached the biller; recovered by the follow-up worker.</summary>
    public static readonly Error Interrupted = new(
        "PAYMENT_INTERRUPTED", "PayLink stopped before your payment reached the biller. No money was taken; please pay again.", ErrorKind.Rule);

    public static readonly Error PaymentNotFound = Error.NotFound("PAYMENT_NOT_FOUND", "There is no such payment.");

    public static Error InvalidInput(string message) => new("INVALID_INPUT", message, ErrorKind.Validation);
}
