namespace PayLink.Modules.Payments;

/// <summary>Payment settings, bound from the "Payments" section of appsettings.json (§2.6).</summary>
public sealed class PaymentsOptions
{
    public const string SectionName = "Payments";

    /// <summary>quote.ttl_minutes: a Quote can be paid for this long (D-03).</summary>
    public int QuoteTtlMinutes { get; set; } = 15;

    /// <summary>idempotency.ttl_hours: how long a repeated Idempotency-Key returns the first payment (D-33).</summary>
    public int IdempotencyTtlHours { get; set; } = 24;

    /// <summary>retries.unknown.delays_minutes: status inquiries for an Unknown payment, counted from entering Unknown (D-30).</summary>
    public int[] UnknownRequeryDelaysMinutes { get; set; } = [];

    /// <summary>
    /// A payment still SentToBiller this long after it was sent, with no reply recorded, becomes Unknown.
    /// Normally the gateway's live timeout does this; this catches a server restart in the middle of a call.
    /// </summary>
    public int ReplyDueSeconds { get; set; } = 60;

    /// <summary>How often the follow-up worker looks for due re-queries and overdue answers. 0 turns it off (tests run it by hand).</summary>
    public int FollowUpPollSeconds { get; set; } = 15;

    /// <summary>
    /// A payment still Initiated or FundsHeld this long after its last change was left half-way by a stopped process:
    /// the follow-up worker rejects it (Initiated) or sends it on (FundsHeld). A normal payment passes both in milliseconds.
    /// </summary>
    public int StalledPaymentSeconds { get; set; } = 120;

    /// <summary>ADR-004: how often the outbox relay looks for unsent events when nothing woke it. 0 turns it off.</summary>
    public int OutboxPollMilliseconds { get; set; } = 1000;

    /// <summary>ADR-004: rows sent per relay round.</summary>
    public int OutboxBatchSize { get; set; } = 50;

    /// <summary>ADR-004: after this many failed attempts an outbox row is parked for support.</summary>
    public int OutboxMaxAttempts { get; set; } = 10;

    /// <summary>The business day of the daily totals (US-10.02) is the calendar day in this time zone (D-01).</summary>
    public string BusinessTimeZone { get; set; } = "Africa/Cairo";

    /// <summary>reversal.include_fee: an approved Reversal gives back amount + fee (true) or the amount alone (D-11).</summary>
    public bool ReversalIncludeFee { get; set; } = true;
}
