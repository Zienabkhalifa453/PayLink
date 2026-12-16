using PayLink.Contracts.Billers;

namespace PayLink.Modules.Payments.Domain;

/// <summary>
/// Every answer a biller gave about a payment, and what it did (D-23, D-32): duplicates and conflicts are
/// kept here for support (US-5.03 AC2, AC4), next to the payment's own status history.
/// </summary>
public sealed class BillerAnswerRecord
{
    private BillerAnswerRecord()
    {
    }

    public Guid Id { get; private set; }

    public Guid PaymentId { get; private set; }

    public BillerAnswerSource Source { get; private set; }

    public BillerAnswerKind Kind { get; private set; }

    public string? BillerReference { get; private set; }

    public string? FailureCode { get; private set; }

    /// <summary>The biller's own error code, before mapping.</summary>
    public string? RawCode { get; private set; }

    public BillerResultEffect Effect { get; private set; }

    public DateTimeOffset ReceivedAt { get; private set; }

    public static BillerAnswerRecord Of(
        Guid paymentId, BillerAnswer answer, BillerAnswerSource source, BillerResultEffect effect, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return new BillerAnswerRecord
        {
            Id = Guid.NewGuid(),
            PaymentId = paymentId,
            Source = source,
            Kind = answer.Kind,
            BillerReference = answer.BillerReference,
            FailureCode = answer.FailureCode,
            RawCode = answer.RawCode,
            Effect = effect,
            ReceivedAt = now,
        };
    }
}
