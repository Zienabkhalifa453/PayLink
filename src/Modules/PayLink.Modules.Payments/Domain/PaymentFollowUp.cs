namespace PayLink.Modules.Payments.Domain;

/// <summary>
/// What PayLink still waits for on a payment sent to a biller: an answer by <see cref="AnswerDueAt"/>
/// (reply or TopUpNet callback, D-12), or, once Unknown, the next status inquiry (D-30, D-31).
/// Closed when the payment gets its final answer.
/// </summary>
public sealed class PaymentFollowUp
{
    private PaymentFollowUp()
    {
    }

    public Guid PaymentId { get; private set; }

    public string Reference { get; private set; } = string.Empty;

    public string BillerCode { get; private set; } = string.Empty;

    /// <summary>While SentToBiller: without an answer by then, the payment becomes Unknown.</summary>
    public DateTimeOffset? AnswerDueAt { get; private set; }

    /// <summary>When the payment entered Unknown; re-query delays count from here (D-30).</summary>
    public DateTimeOffset? UnknownSince { get; private set; }

    public int RequeryAttempts { get; private set; }

    /// <summary>The next status inquiry; null when there is none left (then reconciliation decides, D-13).</summary>
    public DateTimeOffset? NextRequeryAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public static PaymentFollowUp Start(Payment payment, DateTimeOffset answerDueAt)
    {
        ArgumentNullException.ThrowIfNull(payment);
        return new PaymentFollowUp
        {
            PaymentId = payment.Id,
            Reference = payment.Reference,
            BillerCode = payment.BillerCode,
            AnswerDueAt = answerDueAt,
        };
    }

    /// <summary>The biller accepted and will answer later (TopUpNet): wait until then (D-12).</summary>
    public void ExpectAnswerBy(DateTimeOffset answerDueAt) => AnswerDueAt = answerDueAt;

    /// <summary>The payment became Unknown: plan the status inquiries at the configured delays (D-30).</summary>
    public void EnterUnknown(DateTimeOffset now, IReadOnlyList<int> delaysMinutes)
    {
        ArgumentNullException.ThrowIfNull(delaysMinutes);
        AnswerDueAt = null;
        UnknownSince = now;
        RequeryAttempts = 0;
        NextRequeryAt = delaysMinutes.Count > 0 ? now.AddMinutes(delaysMinutes[0]) : null;
    }

    /// <summary>One status inquiry is being sent now; plans the next one, or none after the last (US-4.06 AC3).</summary>
    public void CountRequery(IReadOnlyList<int> delaysMinutes)
    {
        ArgumentNullException.ThrowIfNull(delaysMinutes);
        RequeryAttempts++;
        NextRequeryAt = RequeryAttempts < delaysMinutes.Count && UnknownSince is { } since
            ? since.AddMinutes(delaysMinutes[RequeryAttempts])
            : null;
    }

    /// <summary>A final answer arrived: nothing more to wait for (US-4.06 AC4).</summary>
    public void Close(DateTimeOffset now)
    {
        ClosedAt = now;
        AnswerDueAt = null;
        NextRequeryAt = null;
    }
}
